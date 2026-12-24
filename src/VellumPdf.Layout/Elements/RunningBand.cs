// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// A header or footer band repeated on every page.
/// Text supports <c>{page}</c> (the current page number, or its label when the document defines
/// page-label ranges) and <c>{pages}</c> (total page count)
/// tokens, which are substituted at render time. With <see cref="ChapterToken"/> set, a save
/// also substitutes <c>{chapter}</c>, the title of the chapter the page is in, and with
/// <see cref="RangePagesToken"/> set, <c>{rangepages}</c>, the number of pages in the page's
/// page-label range.
/// </summary>
/// <remarks>
/// A null template throws from <see cref="Resolve"/> / save (#531). Overlong text is
/// truncated, and refused only in strict mode; see <see cref="Template"/>.
/// <para><b><c>{page}</c> prints the page's label once the document defines a page-label
/// range.</b> A range comes from <see cref="Document.PageLabel"/> or
/// <see cref="PageBreak.PageLabel"/>; with none, <c>{page}</c> prints the decimal page number, byte
/// for byte as it always has. With one, it prints what a viewer shows for the page, such as
/// <c>iv</c> or <c>A-9</c>, and a page before the first range reads its decimal number. The label
/// is copied as it is and is never scanned again, so a prefix that holds <c>{pages}</c> prints that
/// text. <c>{pages}</c> stays the number of pages in the document, a recto break's blank page
/// included, and that blank page has no band. <see cref="Resolve"/> is given the number and knows no
/// range, so it never substitutes a label.</para>
/// <para><b>A band is the document's, or a page-label range's.</b> <see cref="Document.Header"/> and
/// <see cref="Document.Footer"/> are drawn on every page that has no band of a range's own; a
/// <see cref="PageLabelRange"/> can carry a header and a footer for its pages, or none. Both kinds of
/// band are drawn, tokenised, cut and reported alike, and the height reserved on every page is the
/// largest over all of them; see <see cref="PageLabelRange.Header"/>. With
/// <see cref="RangePagesToken"/> set, <c>{rangepages}</c> prints the page count of the range the
/// page is in, which is how a body whose pages restart at 1 can print "page 1 of 12" for its own
/// twelve pages; see that property for what a range's pages are.</para>
/// <para><b>A band built from three <see cref="BandZone"/> values draws a left, a centre and a right
/// zone on one line.</b> Each zone holds styled runs or a logo, and each run resolves the same
/// tokens as a template, through the same scan and the same passes, so a zone that holds
/// <c>{pages}</c> costs the save what a string band that holds it costs. The zones take the content
/// box's left edge, centre and right edge. A zoned band has no <see cref="Template"/> (it is empty),
/// <see cref="Style"/> and <see cref="Alignment"/> read their defaults and mean nothing, and
/// <see cref="Resolve"/> throws.</para>
/// <para><b>The text box is the one measure of height.</b> Its height is the largest ascent plus the
/// largest descent over the runs of the band, each taken from the font's own bounding box and scaled
/// by the run's font size. All the text of the band sits on one baseline, with that box centred in
/// what a <see cref="Rule"/> leaves of the band. A rule occupies <see cref="BandRule.Width"/> points,
/// <see cref="BandRule.EdgeGap"/> in from its edge, and keeps a clearance of 1 point from the text box
/// and the logos. The band's height must be at least the box height plus the rule's width, clearance
/// and edge gap, so the rule never touches
/// text drawn inside the font's own bounding box: an embedded font's <c>head</c> box, or Adobe's AFM
/// <c>FontBBox</c> for a Standard 14 face. A Standard 14 face is not embedded, so a viewer that draws
/// it in a font of its own can draw glyphs past that box, and nothing here bounds them. Embed a font
/// where the rule must stay clear. A logo is as tall as the band less the rule's width,
/// clearance and edge gap. The box is the largest the font's box makes it, so the glyphs of ordinary text are
/// smaller and the visible gap to a rule is usually larger.</para>
/// <para><b>Zones that would overlap are decided by priority and cut, not overprinted.</b> A logo is
/// never cut. A text zone takes the room the zones before it in this order left it, with a gap of
/// <see cref="ZoneGap"/> points to the next drawn zone: first every logo, then the right zone, then
/// the left, then the centre. Priority follows the zone, not the side it stands on, so swapping
/// sides on even pages (see <see cref="MirrorZones"/>) does not change which zone is cut. The centre
/// zone stays centred, so it gets twice the room of the nearer neighbour.</para>
/// <para><b>A zone is cut as one text.</b> The cut falls at the last literal space of the zone that
/// fits, in any run, and a boundary between two runs counts only when a space stands there. A space at
/// the very start of the zone is not a cut point, and in a run of spaces only the first one is.
/// A resolved token (the page number, the page count or the chapter title) is never cut inside: it is
/// drawn whole or not at all, and spaces inside a chapter title are not cut points. A zone with no
/// space before the overflow is cut after the last whole token or literal character that fits, which
/// can mid-word split literal text but never a token. A zone of which nothing fits is dropped. The
/// cut is reported through <see cref="Document.BandTruncations"/> and
/// <see cref="LayoutDiagnosticCode.BandTruncated"/> as for a string band, once per band and kind, naming
/// the page that lost the most; its counts are the characters of every zone of that page added together.
/// <b>The save refuses these before it draws:</b> logos that cannot stand side by side with the
/// gap between them, a logo wider than the content box or that would be written with no area, and a
/// height below the text box plus the rule's width, clearance and edge gap. Each throws
/// <see cref="InvalidOperationException"/> naming the band. Runs that together resolve to more than
/// <see cref="int.MaxValue"/> characters on one page, which a template repeating <c>{chapter}</c> can
/// reach, are refused where the band is drawn with the same exception.</para>
/// </remarks>
public sealed class RunningBand
{
    /// <summary>
    /// Whether a save substitutes <c>{chapter}</c> in <see cref="Template"/>: the title of the
    /// chapter the page is in. The default is <see langword="false"/>, which leaves the text
    /// <c>{chapter}</c> as given, as a band has always done.
    /// </summary>
    /// <remarks>
    /// <b>The save refuses two titles; the property itself refuses nothing.</b> A save of a band
    /// with the property set and no <c>{chapter}</c> in the template saves the same bytes as with
    /// it unset. The value is read when a save lays the document out.
    /// <para>A chapter is a level-0 <see cref="Heading"/> added to the document. The page shows the
    /// first one whose first line is on the page, and when none starts there, the last one drawn
    /// on an earlier page. A heading that splits over a page break counts on the page it starts
    /// on and is not a new chapter on the next. A page before the first level-0 heading shows no
    /// text where the token stands, and the rest of the template is drawn as it is written. A
    /// page that holds no band, such as the blank page a recto break inserts, shows no title, and
    /// a page where a chapter starts partway down shows that chapter, although the one before it
    /// holds the top of the page. The title is the heading's <see cref="Heading.BookmarkTitle"/>
    /// when it has one, and otherwise its text with the <see cref="TextRun.ActualText"/> of each
    /// run that has one in place of that run's text. A tab, a line break, a form feed or another
    /// control white-space character in it is drawn as a space. Headings of other levels, and
    /// anything a custom <see cref="IRenderer"/> draws, start no chapter.</para>
    /// <para>The token is replaced by the title as it is, so a <c>{page}</c> or <c>{chapter}</c>
    /// in the title prints as that text. The title is measured and cut with the rest of the band, so one
    /// that does not fit is truncated and reported as <see cref="Template"/> says, and a character
    /// its font lacks is reported as for any band text. The chapter does not change the page
    /// count, because the band's height is fixed.</para>
    /// <para><b>An unpaired surrogate in the title is refused.</b> A save throws
    /// <see cref="ArgumentException"/> where the band is drawn, when the band's font is embedded
    /// and the title it prints holds one, whatever font the heading is set in; see
    /// <see cref="TextStyle.FontRef"/>.</para>
    /// <para><b>A resolved text longer than <see cref="int.MaxValue"/> characters is refused.</b> A
    /// template that repeats <c>{chapter}</c> so often that the titles it prints add up to more
    /// than that makes the save throw <see cref="InvalidOperationException"/> where the band is
    /// drawn, because no string could hold the text.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the title holds an unpaired surrogate and the band's font is
    /// embedded.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, when the resolved text passes
    /// <see cref="int.MaxValue"/> characters.
    /// </exception>
    public bool ChapterToken { get; init; }

    /// <summary>
    /// Whether a save substitutes <c>{rangepages}</c> in <see cref="Template"/> and in the runs of a
    /// zoned band: the number of pages in the page-label range the page is in. The default is
    /// <see langword="false"/>, which leaves the text <c>{rangepages}</c> as given, as a band has
    /// always done.
    /// </summary>
    /// <remarks>
    /// <b>The property itself refuses nothing, and it is read when a save lays the document
    /// out.</b> A band with the property set and no <c>{rangepages}</c> in its text saves the same
    /// bytes as with it unset. <see cref="Resolve"/> is given no range and leaves the token as
    /// written, whether or not the property is set; a save substitutes it.
    /// <para>A range's pages are those from the page it starts on to the page before the next range
    /// starts, or to the last page of the document. The count is decimal whatever the range's
    /// <see cref="PageLabelRange.Style"/>. The blank page a <see cref="PageBreak.Recto"/> break
    /// inserts belongs to the range before the break and is counted there, as <c>{pages}</c> counts
    /// it, and it draws no band, so no count shows on it. The pages before the first range form one
    /// range of their own, which draws the document's bands and counts its own pages. A document
    /// with no range at all prints what <c>{pages}</c> prints. A <see cref="PageLabelRange"/> used at
    /// two breaks is two ranges, each counting its own pages. The count is of the pages as the last
    /// counting pass laid them out, so it follows the same passes <c>{pages}</c> does, and a page
    /// reference that moves the start of a range moves the count with it.</para>
    /// <para>The token costs what <c>{pages}</c> costs, and it is exactly as reliable: nothing
    /// compares the drawing pass with the counting pass for it, and nothing refuses it. A renderer
    /// of your own that answers differently on the drawing pass than it did on the counting pass
    /// leaves the count as the last counting pass laid it out.</para>
    /// </remarks>
    public bool RangePagesToken { get; init; }

    /// <summary>Text template — may contain {page} and/or {pages}, {chapter} when
    /// <see cref="ChapterToken"/> is set, and {rangepages} when <see cref="RangePagesToken"/> is
    /// set.</summary>
    /// <remarks>
    /// <b>A brace token the band does not replace is reported, and refused only in strict
    /// mode.</b> A token is <c>{</c>, optional spaces, one or more ASCII letters, digits or
    /// underscores, optional spaces and <c>}</c>. A token whose text is not exactly a placeholder the
    /// band replaces, such as <c>{total}</c>, <c>{Page}</c> or <c>{ page }</c>, is drawn as written
    /// and listed once per band, kind (header or footer) and token in
    /// <see cref="Document.Diagnostics"/> as <see cref="LayoutDiagnosticCode.UnknownBandToken"/>,
    /// whether or not a page draws the band. With <see cref="Document.StrictDiagnostics"/> set, the
    /// save throws <see cref="InvalidOperationException"/> naming the band and the token, before any
    /// layout; a band that cannot be changed after it is built, such as one on a
    /// <see cref="PageBreak"/> range, saves with strict mode off. <c>{</c>, <c>}</c>, <c>{}</c> and <c>{a b}</c> are not tokens and are never
    /// reported. <b>Do not pass</b> a token you want drawn as written; a later major will refuse it.
    /// <see cref="Resolve"/> reports nothing.
    /// <para>A band is one line: a tab, a line feed, a carriage return, a form feed or any other
    /// white-space control character in the template is drawn as one space and measured as one,
    /// so a carriage return and line feed pair is two spaces, and no white-space control
    /// character reaches the font from it. The same holds for the text a
    /// <see cref="PageLabelRange"/> prints for <c>{page}</c>. None of these characters is reported
    /// as <see cref="LayoutDiagnosticCode.NotdefGlyph"/> or
    /// <see cref="LayoutDiagnosticCode.UnencodableCharacter"/>, so
    /// <see cref="Document.StrictDiagnostics"/> does not refuse a band for one. A control
    /// character that is not white space, such as U+0001, is written as it is;
    /// <see cref="LayoutDiagnosticCode.NotdefGlyph"/> says when it is reported.</para>
    /// <para>Not checked when it is set: the constructor stores a null template, and the save
    /// throws <see cref="ArgumentNullException"/> where the band is first drawn. A template that
    /// does not fit the content box is truncated, and refused only in strict mode;
    /// <see cref="VellumPdf.Layout.Rendering.DocumentRenderer.BandTruncations"/> says when it
    /// counts as not fitting. The cut is reported through <c>Document.BandTruncations</c>,
    /// <c>DocumentRenderer.BandTruncations</c> and, with error severity, as
    /// <see cref="LayoutDiagnosticCode.BandTruncated"/> in <see cref="Document.Diagnostics"/>. With
    /// <see cref="Document.StrictDiagnostics"/> set, the save throws
    /// <see cref="InvalidOperationException"/> from the save, not from this property, and 3.0 will
    /// refuse it always. Pass an empty string for a band that draws no text, never
    /// <see langword="null"/>.</para>
    /// <para>The cut bounds the advance width, <b>not</b> the ink. Side bearings and italic
    /// overhang can still paint a little past it. Nothing in this package sets a clip path.</para>
    /// <para><b>Attention</b>: truncation does nothing for text whose glyphs measure zero, because
    /// each character is measured at the advance of the glyph the font gives it. Every glyph of
    /// <see cref="VellumPdf.Fonts.Standard14.Symbol"/> and
    /// <see cref="VellumPdf.Fonts.Standard14.ZapfDingbats"/> measures zero, and so do the control
    /// characters U+0000 to U+001F in every standard-14 font, except U+0009 to U+000D, which the
    /// band draws as spaces. Any length of such text fits and is
    /// drawn in full. Courier measures U+007F at 600 units where Helvetica measures it at zero. In
    /// an embedded font the other control characters take the font's own widths: Calibri measures
    /// U+0000 at zero, and Arial measures every C0 control at 750 units.</para>
    /// <para>You get one report per band and kind per render, naming the page that lost the most rather
    /// than the first page cut. A <c>{page}</c> or <c>{pages}</c> token lengthens the resolved
    /// text as the number gains digits, so the worst page is the one that tells you how much
    /// shorter the template has to be.</para>
    /// <para>The cost of drawing a band on a page follows the characters that fit the content
    /// width, not the length of the template. The save produces those characters plus one of
    /// look-ahead, two when that character is a high surrogate and more text follows, and the
    /// word-boundary cut then drops some of them from what is drawn. A template of 100,000
    /// characters costs a page about what one of 200 does when both are cut at the same width.
    /// Text that measures zero is drawn in full, as the attention above says, and so costs its
    /// whole length on every page.</para>
    /// <para><b>A resolved text longer than <see cref="int.MaxValue"/> characters is refused.</b>
    /// With <see cref="ChapterToken"/> set, a template that repeats <c>{chapter}</c> so often that
    /// the titles it prints add up to more than that makes the save throw
    /// <see cref="InvalidOperationException"/>; see <see cref="ChapterToken"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the band measures text that holds an unpaired surrogate in an
    /// embedded font, which can include part of the template it then does not draw; see
    /// <see cref="TextStyle.FontRef"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, when the template holds a token the band does
    /// not replace, or does not fit the content box, and <see cref="Document.StrictDiagnostics"/> is
    /// <see langword="true"/>.
    /// It is also raised when the resolved text passes <see cref="int.MaxValue"/> characters.
    /// </exception>
    public string Template { get; }

    /// <summary>The text style of the band.</summary>
    /// <remarks>
    /// A null style passed to the constructor is replaced by <see cref="TextStyle.Default"/>; any
    /// other is stored as given. Refusals on size, leading, font and text colour are on
    /// <see cref="TextStyle"/> and are raised from the save. A <see cref="TextStyle.LinkUri"/> or
    /// <see cref="TextStyle.LinkAnchor"/> in it links the text the band draws, once per page; what
    /// the link covers and when it is left out, a band of only white space and a PDF/UA-1 claim
    /// included, are on <see cref="TextStyle.LinkUri"/>, and the refusals of a
    /// <see cref="TextStyle.LinkAnchor"/> are on that property.
    /// <para>A non-finite channel in <see cref="TextStyle.Color"/> is refused where it is written; see
    /// <see cref="Document"/>. A band that draws nothing, because its template is empty or no part of
    /// it fits the content width, writes no colour, so the channel is not refused there. <b>Do not pass</b> a non-finite channel: 3.0 refuses
    /// it.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the style's size or leading is refused; see
    /// <see cref="TextStyle.FontSize"/> and <see cref="TextStyle.Leading"/>.
    /// </exception>
    /// <inheritdoc cref="Heading.Style" path="/exception[@cref='T:System.IndexOutOfRangeException']"/>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the band measures text that holds an unpaired surrogate in an
    /// embedded font, which can include part of the template it then does not draw; see
    /// <see cref="TextStyle.FontRef"/>. It is also raised when <see cref="Height"/> is null and the
    /// style's size, positive infinity included, or a finite leading is large enough to leave the
    /// page's content area no positive size; see <see cref="TextStyle.FontSize"/> and
    /// <see cref="TextStyle.Leading"/>. A channel of <see cref="TextStyle.Color"/> that is not finite
    /// raises it too, when the band is drawn and writes a colour (see the remarks), because the
    /// canvas refuses the value. A <see cref="TextStyle.FallbackFonts"/> entry that another document
    /// embedded raises it too, before any layout, with <c>ParamName</c> <c>FallbackFonts</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, when the style has
    /// <see cref="TextStyle.FallbackFonts"/> and the band cannot be drawn with them. A font no chain
    /// can extend is refused before any layout, and so is a
    /// <see cref="VellumPdf.Fonts.Standard14"/> primary font under a PDF/A or PDF/UA claim, and the
    /// style of each run of a zoned band; the
    /// document can be saved once the style or the claim is changed. A character of the band's text
    /// that the chain cannot
    /// draw correctly under a claim is refused where the band is drawn, because the text is resolved
    /// for each page and cut to the width, after which the document cannot be saved again; see
    /// <see cref="TextStyle.FallbackFonts"/>.
    /// </exception>
    public TextStyle Style { get; }

    /// <summary>Horizontal alignment of the band text.</summary>
    /// <remarks>
    /// <b>Only <see cref="HorizontalAlignment.Center"/> and <see cref="HorizontalAlignment.Right"/>
    /// are honoured.</b> Any other value is treated as <see cref="HorizontalAlignment.Left"/>, and
    /// nothing reports it: <see cref="HorizontalAlignment.Justify"/>, which a single-line band has
    /// nothing to justify against, and a value the enumeration does not name. The band's default is
    /// centred, so asking for justify loses the centring.
    /// <para>With <see cref="Document.MirrorMargins"/> set, a band treated as left on a left-hand
    /// page is drawn on the right, the outside edge, exactly as an explicit
    /// <see cref="HorizontalAlignment.Left"/> is; see that property.</para>
    /// </remarks>
    public HorizontalAlignment Alignment { get; }

    /// <summary>
    /// Reserved height in points. Defaults to <c>Style.EffectiveLeading + 4</c>.
    /// Caller may override for tighter/looser bands.
    /// </summary>
    /// <remarks>
    /// This reserves space. It does not scale the text: the band's own
    /// <see cref="TextStyle.FontSize"/> decides how large the glyphs are. A height smaller than
    /// the text needs therefore lets the band overlap the content rather than shrinking it.
    /// <para><b>Attention</b>: zero and negative values are not refused, and neither is useful. The
    /// height comes off the page's content box, so both leave the band no room while it is still
    /// drawn, over your content. 3.0 will reject them.</para>
    /// <para>A height that is not a finite number is not checked before the layout; see
    /// <see cref="Document"/>. With a one-paragraph body, a
    /// <c>NaN</c> height is refused as too tall, positive infinity as a content area with no size, and
    /// negative infinity as too many page continuations on a header, but on a footer it writes
    /// <c>NaN</c> into the text matrix, which <see cref="VellumPdf.Canvas.PdfCanvas"/> refuses. Other
    /// bodies give other outcomes: a <c>NaN</c> height above a table is refused by the canvas where
    /// the table is drawn. A band with an empty template draws nothing,
    /// so a negative-infinity footer height there saves when the body fits. <b>Do not pass</b> a
    /// non-finite height: 3.0 refuses it.</para>
    /// <para>A finite height large enough to leave the content area no room is a separate case, and
    /// shares the type again: <see cref="InvalidOperationException"/> while the content area is
    /// still positive, and <see cref="ArgumentException"/> once it reaches exactly zero, on a header and a
    /// footer alike.</para>
    /// <para>A refusal raised before the save writes anything leaves the file a path held as it was.</para>
    /// <para><b>A zoned band refuses a height it cannot hold its text in.</b> Setting a height that is
    /// not a finite number above zero, or is below the text box (the largest ascent plus the largest
    /// descent of the band's runs, from the fonts' bounding boxes), throws
    /// <see cref="ArgumentOutOfRangeException"/> from this property. With a <see cref="Rule"/> the
    /// save also needs the height to be at least the text box plus the rule's width, 1 point of
    /// clearance and <see cref="BandRule.EdgeGap"/>, and throws <see cref="InvalidOperationException"/>
    /// naming the band when it is not, because the text, the rule and the gap do not fit. The default
    /// is the larger of the runs' largest leading plus 4 (<see cref="TextStyle.Default"/>'s leading
    /// plus 4 for a band with no text) and the text box plus the rule's width and clearance, and then
    /// the edge gap on top, so a default height never trips the refusal. A logo is as tall as the band
    /// less the rule's width, clearance and edge gap, so its width follows the height.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this property on a zoned band when the value is not a finite number above zero or
    /// is below the band's text box (the largest ascent plus the largest descent of its runs). A string
    /// band refuses nothing here.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from a save rather than from this property, when a finite height is large enough on
    /// its own that the content area is left with no positive size, or the height is positive
    /// infinity, or <c>NaN</c> or negative infinity where the layout writes the height into an
    /// operand, which the canvas refuses: a footer that draws text with a negative-infinity height,
    /// or a <c>NaN</c> height above a table, for example.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from a save, when the height is <c>NaN</c>, or negative infinity on a header, or a finite
    /// value large enough on its own that the content area is left positive but too small for the
    /// element. The messages differ for each cause, described above.
    /// </exception>
    public double? Height
    {
        get => _height;
        init
        {
            // A string band takes any value, as it always has; only a zoned band, which is new, refuses.
            if (IsZoned && value is { } h)
            {
                if (!double.IsFinite(h) || h <= 0)
                    throw new ArgumentOutOfRangeException(
                        nameof(value), h,
                        FormattableString.Invariant(
                            $"A zoned band's height must be a positive finite number (was {h})."));
                if (h < TextHeight)
                    throw new ArgumentOutOfRangeException(
                        nameof(value), h,
                        FormattableString.Invariant(
                            $"A zoned band's height ({h}) cannot hold its text, whose ascent plus descent is {TextHeight}."));
            }

            _height = value;
        }
    }

    private readonly double? _height;

    /// <summary>Creates a running band from a text template, with optional style and alignment (defaults to centered).</summary>
    /// <remarks>
    /// A null <paramref name="style"/> becomes <see cref="TextStyle.Default"/>, not the style set
    /// with <see cref="Document.SetDefaultFont"/>. A null
    /// <paramref name="template"/> is stored, and the save refuses it where the band is first
    /// drawn, with <see cref="ArgumentNullException"/>. It is not refused earlier, because a band
    /// that is replaced before the save is never drawn. <b>Do not pass</b> a null template: 3.0
    /// refuses it here. An empty template is not null and is accepted.
    /// <para>The font of a band with no style is Helvetica, which is not embedded. While
    /// <see cref="Document.Conformance"/> is not
    /// <see cref="VellumPdf.Document.PdfConformance.None"/> the save reports the element as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/> in <see cref="Document.Diagnostics"/> and
    /// still saves; only <see cref="Document.StrictDiagnostics"/> refuses it. <b>Do not leave the
    /// style out</b> of an element in a PDF/A or PDF/UA document; give it a style with an embedded
    /// font. A later major version refuses an element that falls back to Helvetica under either
    /// claim.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from
    /// this constructor, when <paramref name="template"/> is <see langword="null"/> and the band is
    /// drawn. <c>ParamName</c> is <c>template</c>. The document cannot be saved again.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the band measures text that holds an unpaired surrogate in an
    /// embedded font, which can include part of the template it then does not draw; see
    /// <see cref="TextStyle.FontRef"/>. It is also raised when <see cref="Height"/> is null and the
    /// style's size, positive infinity included, or a finite leading is large enough to leave the
    /// page's content area no positive size; see <see cref="TextStyle.FontSize"/> and
    /// <see cref="TextStyle.Leading"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style's size or leading is refused; see
    /// <see cref="TextStyle.FontSize"/> and <see cref="TextStyle.Leading"/>.
    /// </exception>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this constructor, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value
    /// the enumeration does not name and the font is selected on a page; see
    /// <see cref="TextStyle.FontRef"/>.
    /// </exception>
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
    // RS0027 asks that an overload with optional parameters have the most parameters of its
    // overloads. This constructor shipped first with three, and the zoned constructor has three too.
    // A call whose first argument has a type means one of them; the literals null and default, as in
    // new RunningBand(default, default, default), match both and no longer compile (CS0121). Callers
    // that are already compiled bind by signature and are unaffected. A factory would not do for the
    // zoned form, because Height, Rule and MirrorZones are init-only and a caller sets them in an
    // object initializer on a constructor.
#pragma warning disable RS0027
    public RunningBand(string template, TextStyle? style = null, HorizontalAlignment alignment = HorizontalAlignment.Center)
    {
        Template = template;
        Style = style ?? TextStyle.Default;
        Alignment = alignment;
    }
#pragma warning restore RS0027

    /// <summary>The smallest gap, in points, between two drawn zones of a zoned band.</summary>
    private const double DefaultZoneGap = 6;

    private readonly BandZone?[]? _zones;
    private double _zoneGap = DefaultZoneGap;
    private bool _mirrorZones;
    private BandRule? _rule;

    /// <summary>
    /// Creates a band of three zones on one line: left, centre and right.
    /// </summary>
    /// <param name="left">The zone at the content box's left edge. <see cref="BandZone.Empty"/> for none.</param>
    /// <param name="center">The zone centred on the content box. <see cref="BandZone.Empty"/> for none.</param>
    /// <param name="right">The zone at the content box's right edge. <see cref="BandZone.Empty"/> for none.</param>
    /// <remarks>
    /// <b>A null zone is refused here.</b> The constructor throws <see cref="ArgumentNullException"/>
    /// naming it; pass <see cref="BandZone.Empty"/> for a side with nothing on it. What each zone
    /// holds is checked when the zone is built; see <see cref="BandZone"/>. How zones that do not fit
    /// side by side are cut, and what the save refuses, is on this class. The band is a
    /// <see cref="Document.Header"/> or <see cref="Document.Footer"/> value like any other.
    /// <para><b>Do not read</b> <see cref="Template"/>, <see cref="Style"/> or <see cref="Alignment"/>
    /// of a zoned band: it reads its text from its zones, and they hold defaults that mean
    /// nothing.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">A zone is <see langword="null"/>.</exception>
    public RunningBand(BandZone left, BandZone center, BandZone right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(center);
        ArgumentNullException.ThrowIfNull(right);
        _zones = [left, center, right];
        Template = "";
        Style = TextStyle.Default;
        Alignment = HorizontalAlignment.Center;
    }

    /// <summary>Whether the band was built from three zones.</summary>
    internal bool IsZoned => _zones is not null;

    /// <summary>The zone at the content box's left edge, or <see langword="null"/> for a string band.</summary>
    public BandZone? Left => _zones?[0];

    /// <summary>The zone centred on the content box, or <see langword="null"/> for a string band.</summary>
    public BandZone? Center => _zones?[1];

    /// <summary>The zone at the content box's right edge, or <see langword="null"/> for a string band.</summary>
    public BandZone? Right => _zones?[2];

    /// <summary>
    /// A line along the band's top or bottom edge, or <see cref="BandRule.EdgeGap"/> in from it, or
    /// <see langword="null"/> (the default) for none.
    /// </summary>
    /// <remarks>
    /// Nothing is refused here, because a <see cref="BandRule"/> is checked when it is built. A string
    /// band may carry a rule too, drawn from its edge as on a zoned band; a string band's height is not
    /// checked against it, so a rule whose width and <see cref="BandRule.EdgeGap"/> pass the band's
    /// height is drawn past the band, and one wider than the room around the text, or moved onto the text by the
    /// gap, overlaps the text. A zoned band's save checks the height, as <see cref="Height"/> says.
    /// The rule is drawn on every page that has the band, including one where the band draws no text; a
    /// blank page a recto break inserts has no band and no rule.
    /// </remarks>
    public BandRule? Rule
    {
        get => _rule;
        init => _rule = value;
    }

    /// <summary>
    /// The smallest gap in points the zones of a zoned band keep between each other, 6 by default.
    /// </summary>
    /// <remarks>
    /// <b>A gap that is not a finite number of at least zero is refused here</b> with
    /// <see cref="ArgumentOutOfRangeException"/>, and so is any value on a string band, with
    /// <see cref="InvalidOperationException"/>, which has no zones. The gap applies between two zones
    /// that both draw something; the cut of a text zone and the check of the logos use it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least zero.</exception>
    /// <exception cref="InvalidOperationException">The band is a string band.</exception>
    public double ZoneGap
    {
        get => _zoneGap;
        init
        {
            RequireZoned(nameof(ZoneGap));
            if (!double.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(
                    nameof(value), value,
                    FormattableString.Invariant(
                        $"A zone gap must be a finite number of at least zero (was {value})."));
            _zoneGap = value;
        }
    }

    /// <summary>
    /// Whether a zoned band swaps its left and right zones on even-numbered pages when the document
    /// mirrors its margins. The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>
    /// <b>The swap needs <see cref="Document.MirrorMargins"/>; with it unset the property does
    /// nothing.</b> A page counts as even by its physical position in the document, the number the
    /// margins use, and not by its page label: a decimal body that follows three pages of roman front
    /// matter has its first page, labelled 1, at physical page 4, and it swaps. A blank page a recto
    /// break inserts counts as a physical page and has no band. The centre zone stays where it is,
    /// and the priority of the zones follows the zone, not the side; see this class. Setting it on a
    /// string band throws <see cref="InvalidOperationException"/>, because a string band mirrors its
    /// alignment already; see <see cref="Alignment"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The band is a string band.</exception>
    public bool MirrorZones
    {
        get => _mirrorZones;
        init
        {
            RequireZoned(nameof(MirrorZones));
            _mirrorZones = value;
        }
    }

    private void RequireZoned(string member)
    {
        if (!IsZoned)
            throw new InvalidOperationException(
                $"{member} applies to a band built from three zones, and this band is a string band.");
    }

    private IEnumerable<TextRun> AllRuns() =>
        _zones is null ? [] : _zones.SelectMany(z => z!.Runs);

    /// <summary>Clearance in points kept between a rule and the text box or a logo.</summary>
    internal const double RuleGap = 1;

    private (double Ascent, double Descent)? _textExtent;

    /// <summary>
    /// The largest ascent and the largest descent of the runs in points: each font's bounding box
    /// scaled by the run's size. Zero for a band with no text.
    /// </summary>
    internal (double Ascent, double Descent) TextExtent =>
        _textExtent ??= AllRuns().Aggregate((Ascent: 0.0, Descent: 0.0), (acc, run) =>
        {
            var (ascent, descent) = BandFontExtent.Of(run.Style.FontRef);
            return (Math.Max(acc.Ascent, ascent * run.Style.FontSize), Math.Max(acc.Descent, descent * run.Style.FontSize));
        });

    /// <summary>The height of the text box: the largest ascent plus the largest descent.</summary>
    internal double TextHeight => TextExtent.Ascent + TextExtent.Descent;

    /// <summary>What the rule takes from the band on its side: its width, clearance and edge gap, or zero.</summary>
    internal double RuleClearance => RuleRoom + RuleEdgeGap;

    private double RuleRoom => Rule is { } rule ? rule.Width + RuleGap : 0;

    private double RuleEdgeGap => Rule?.EdgeGap ?? 0;

    // The least height that holds the text and the rule. The gap is added last here and in the default
    // height, so that rounding cannot put the default below it.
    private double ContentHeight => TextHeight + RuleRoom + RuleEdgeGap;

    // The runs are immutable, so the largest leading is read once; EffectiveHeight is read for every
    // element placed, and a band of many runs would otherwise be scanned each time.
    private double? _leadingHeight;

    private double ZonedDefaultHeight =>
        Math.Max(
            _leadingHeight ??= AllRuns().Select(r => r.Style.EffectiveLeading).DefaultIfEmpty(TextStyle.Default.EffectiveLeading).Max() + 4,
            TextHeight + RuleRoom) + RuleEdgeGap;

    /// <summary>The height a logo is drawn at: the band less what the rule takes.</summary>
    internal double LogoHeight => EffectiveHeight - RuleClearance;

    private BandTemplate[][]? _zoneTemplates;

    /// <summary>
    /// The runs of a zoned band scanned once, indexed by zone and run: the same scan a template gets,
    /// with the band's <see cref="ChapterToken"/>.
    /// </summary>
    internal BandTemplate[][] ZoneTemplates =>
        _zoneTemplates ??= [.. _zones!.Select(z => z!.Runs.Select(r => BandTemplate.Compile(r.Text, ChapterToken, RangePagesToken)).ToArray())];

    private bool? _usesRangePages;

    /// <summary>
    /// Whether the band prints <c>{rangepages}</c>: the token is on and the text holds it. Read once,
    /// because a page asks and a zoned band would add up every run each time.
    /// </summary>
    internal bool UsesRangePages => _usesRangePages ??= RangePagesToken && CountOf(BandToken.RangePages) > 0;

    /// <summary>How often a token occurs in the band, over the template or over every run.</summary>
    internal int CountOf(BandToken token) =>
        _zones is null
            ? Compiled.TokenCounts[(int)token]
            : ZoneTemplates.Sum(zone => zone.Sum(t => t.TokenCounts[(int)token]));

    /// <summary>The width of a zone's logo at <see cref="LogoHeight"/>, in points; zero for a zone with no image.</summary>
    internal double LogoWidth(int zone)
    {
        var image = _zones![zone]!.Image;
        return image is null ? 0 : LogoHeight * image.Image.Width / image.Image.Height;
    }

    /// <summary>
    /// Refuses, before anything is drawn, what the band's own members decide: a height too small for
    /// the text box and the rule, a logo that would be written with no area, and logos that cannot
    /// stand side by side. Does nothing for a string band. Called once by each save.
    /// </summary>
    internal void ValidateZones(RunningBandKind kind, double contentWidth, string? owner = null)
    {
        if (!IsZoned) return;

        // The band's name in a message: "The header band's logo" for the document's, and for a range's
        // band "The logo of the header of the range ...", with the owner as the caller names it. A
        // possessive on a name that ends in a clause reads badly, so a range's band takes "of".
        var name = kind == RunningBandKind.Header ? "header" : "footer";
        string Of(string thing) => owner is null ? $"The {name} band's {thing}" : $"The {thing} of {owner}";
        var height = EffectiveHeight;
        var need = ContentHeight;
        if (height < need)
            throw new InvalidOperationException(
                (owner is null
                    ? FormattableString.Invariant($"The {name} band's height ({height}) cannot hold its content: its text box is {TextHeight} tall")
                    : FormattableString.Invariant($"The height ({height}) of {owner} cannot hold its content: its text box is {TextHeight} tall")) +
                (Rule switch
                {
                    { EdgeGap: > 0 } r => FormattableString.Invariant(
                        $" and its rule is {r.Width} wide with a clearance of {RuleGap} and an edge gap of {r.EdgeGap}, which needs {need}. Give the band a height of at least {need}, ") +
                        // A smaller gap helps only where the height holds the text and the rule without one.
                        (height >= TextHeight + RuleRoom ? "leave Height unset, or use a smaller BandRule.EdgeGap." : "or leave Height unset."),
                    { } r => FormattableString.Invariant($" and its rule is {r.Width} wide with a clearance of {RuleGap}, which needs {need}."),
                    null => FormattableString.Invariant($", which needs {need}."),
                }));

        var widths = new[] { LogoWidth(0), LogoWidth(1), LogoWidth(2) };
        for (var z = 0; z < 3; z++)
        {
            if (widths[z] == 0 && _zones![z]!.Image is null) continue;

            // A size the canvas writes with five decimals is written as 0 below 5e-6.
            if (!(LogoHeight >= 5e-6) || !(widths[z] >= 5e-6))
                throw new InvalidOperationException(
                    FormattableString.Invariant(
                        $"{Of("logo")} would be {widths[z]} wide and {LogoHeight} tall, which is written as no area. Give the band a height that leaves the logo at least 5e-6 points each way."));
            if (widths[z] > contentWidth)
                throw new InvalidOperationException(
                    FormattableString.Invariant(
                        $"{Of("logo")} is {widths[z]} wide at the band's height, and the content box is {contentWidth} wide."));
        }

        // The gap is kept between neighbours that both draw something. Swapping the left and right
        // zones on a page changes none of these sums, because the centre is centred, so one check
        // serves both kinds of page.
        var (left, center, right) = (widths[0], widths[1], widths[2]);
        var centerStart = (contentWidth - center) / 2;
        if ((left > 0 && right > 0 && left + right + ZoneGap > contentWidth)
            || (left > 0 && center > 0 && left + ZoneGap > centerStart)
            || (center > 0 && right > 0 && right + ZoneGap > centerStart))
            throw new InvalidOperationException(
                FormattableString.Invariant(
                    $"{Of("logos")} do not fit side by side in a content box {contentWidth} wide with a gap of {ZoneGap}."));
    }

    /// <summary>Returns the effective band height (leading + small padding).</summary>
    /// <remarks>
    /// <see cref="Height"/> when set. Otherwise, for a string band, <see cref="Style"/>'s leading plus
    /// 4, and for a zoned band the largest leading of its runs plus 4, raised to hold the text box and
    /// the rule, plus <see cref="BandRule.EdgeGap"/>; see <see cref="Height"/>. A set non-finite or negative
    /// <see cref="Height"/> is returned as given.
    /// </remarks>
    public double EffectiveHeight => Height ?? (IsZoned ? ZonedDefaultHeight : Style.EffectiveLeading + 4);

    /// <summary>Substitutes <c>{page}</c> and <c>{pages}</c> in <see cref="Template"/>.</summary>
    /// <remarks>
    /// <c>{page}</c> becomes the number passed, as a decimal. A save prints the page's label in its
    /// place when the document defines a page-label range; this method is given no range, so it
    /// cannot.
    /// Only the exact lower-case text <c>{page}</c> or <c>{pages}</c> is substituted. The method
    /// knows no headings, so <c>{chapter}</c> is left as given whether or not
    /// <see cref="ChapterToken"/> is set; a save substitutes it. Any other
    /// brace text, <c>{Page}</c>, <c>{ page }</c> and a lone <c>{page</c> included, is left as
    /// given, and a substituted number is never scanned again. A null template is refused here with
    /// <see cref="ArgumentNullException"/>; the save refuses it the same way where the band is
    /// first drawn.
    /// <para><b>The string returned is not always what a save draws.</b> A tab, a line break, a
    /// form feed or another white-space control character in the template, and in a page label, is
    /// returned as written, where a save draws each as one space; see <see cref="Template"/>.
    /// A caller that compares this string with the text of a drawn band sees that
    /// difference.</para>
    /// <para>This builds the whole text, so its cost is the template's length. A save does not call
    /// it: the save resolves a template as it draws, and its cost per page follows the characters
    /// that fit the content width, as <see cref="Template"/> describes.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <see cref="Template"/> is <see langword="null"/>. <c>ParamName</c> is <c>template</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The band is zoned: it has no single template, and a save resolves its runs.
    /// </exception>
    public string Resolve(int pageNumber, int totalPages)
    {
        if (IsZoned)
            throw new InvalidOperationException("A zoned band has no single template to resolve.");

        return (Template ?? throw new ArgumentNullException("template", "The band's template is null."))
            .Replace("{page}", pageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.Ordinal)
            .Replace("{pages}", totalPages.ToString(System.Globalization.CultureInfo.InvariantCulture),
                StringComparison.Ordinal);
    }

    private BandTemplate? _compiled;

    /// <summary>
    /// The template scanned into literal runs and tokens, built on first use and kept: the template
    /// is read-only, so the scan never goes stale. A null template is refused here, with the
    /// exception <see cref="Resolve"/> throws, at the point the band is first drawn.
    /// </summary>
    internal BandTemplate Compiled => _compiled ??= BandTemplate.Compile(Template, ChapterToken, RangePagesToken);
}
