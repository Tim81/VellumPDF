// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Fonts;

namespace VellumPdf.Layout.Core;

/// <summary>Typography properties applied to a run of text.</summary>
/// <remarks>
/// Refusals on <see cref="FontSize"/>, <see cref="Leading"/>, <see cref="FontRef"/> and
/// <see cref="LinkUri"/> fire from calls such as
/// <see cref="VellumPdf.Layout.Document.Save(System.IO.Stream)"/>, the other save overloads and
/// <see cref="VellumPdf.Layout.Rendering.DocumentRenderer.Render"/>, not from the property setter,
/// except where a member's own documentation says its init accessor throws, as
/// <see cref="FallbackFonts"/> does.
/// </remarks>
public sealed class TextStyle
{
    /// <summary>Creates a style with Helvetica, 12 pt, auto leading, and black text.</summary>
    /// <remarks>
    /// Same values as <see cref="Default"/>, as a new instance.
    /// </remarks>
    public TextStyle() { }

    /// <summary>A style with default values (Helvetica, 12 pt, auto leading, black).</summary>
    /// <remarks>
    /// One shared instance. Every property of this type is init-only, so it cannot change.
    /// <para>Its font is Helvetica, which is not embedded. Elements without a style of their own
    /// fall back to it, and under a PDF/A or PDF/UA
    /// <see cref="VellumPdf.Layout.Document.Conformance"/> the save reports each as
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.UnembeddedFont"/>; see
    /// <see cref="FontRef"/>.</para>
    /// </remarks>
    public static readonly TextStyle Default = new();

    /// <summary>
    /// The font to use. Accepts a <see cref="Standard14"/> value (implicit conversion)
    /// or an <see cref="EmbeddedFontHandle"/> returned by <c>Document.UseTrueTypeFont</c>.
    /// </summary>
    /// <remarks>
    /// Stored as given. A null handle saves in Helvetica, and a handle from another document is
    /// refused when the saving document defines no font under its resource name; see
    /// <see cref="VellumPdf.Document.PdfDocument.RegisterEmbeddedFontUsage"/>. A
    /// Standard-14 value the enumeration does not name makes the save throw once the font is
    /// selected on a page, which an empty table cell or list item with this style also does.
    /// <see cref="FallbackFonts"/> names the fonts that draw a character this font has no glyph
    /// for.
    /// <para><see cref="Standard14.Symbol"/> and <see cref="Standard14.ZapfDingbats"/> measure
    /// every character as zero width at any finite size (#470). A paragraph set wholly in either
    /// font is therefore never wrapped. A centred or right-aligned line set wholly in either font
    /// is placed as if it had no width. A justified line holding text in either font can run past
    /// the right edge. A run that follows a Symbol or
    /// ZapfDingbats run on the same line, in a different <see cref="TextStyle"/> instance, can
    /// start where that run starts and be drawn over it.</para>
    /// <para>A Standard-14 font writes a character WinAnsiEncoding cannot represent as
    /// <c>?</c>. The save lists each such character in your text in
    /// <see cref="VellumPdf.Layout.Document.Diagnostics"/> as
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.UnencodableCharacter"/>, which also says
    /// what it leaves out, and with <see cref="VellumPdf.Layout.Document.StrictDiagnostics"/> set
    /// it throws <see cref="InvalidOperationException"/> instead of saving. <b>Do not pass</b> text
    /// the font cannot encode; use an embedded font. A later major version refuses it
    /// always.</para>
    /// <para>An embedded font writes a character it has no glyph for as glyph 0, the <c>.notdef</c>
    /// glyph. The save lists each such character and font in
    /// <see cref="VellumPdf.Layout.Document.Diagnostics"/> as
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.NotdefGlyph"/>, with the clause that
    /// forbids it under a PDF/A or PDF/UA claim, and still saves. The font's ToUnicode map gives
    /// glyph 0 the one entry U+FFFD. <b>Do not pass</b> text the font cannot draw to such a
    /// document. A later major version refuses text the font cannot draw, and a Standard 14 font,
    /// under either claim.</para>
    /// <para>Under PDF/A-2u, PDF/A-2a and PDF/UA-1 a glyph that only U+FEFF reaches is named U+2060
    /// in the font's ToUnicode map, and one that only U+FFFE or U+0000 reaches is named U+FFFD,
    /// because ISO 19005-2, 6.2.11.7.2, and ISO 14289-1, 7.21.7, allow no other value. The save
    /// draws the text and lists each such character in
    /// <see cref="VellumPdf.Layout.Document.Diagnostics"/> as
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.ToUnicodeValueSubstituted"/>, a warning.
    /// Text extraction returns U+2060 or U+FFFD where the text held the character.
    /// <b>Do not pass</b> U+FEFF, which is also a byte order mark, to such a document; remove it
    /// first.</para>
    /// <para>A Standard 14 font is not embedded. While
    /// <see cref="VellumPdf.Layout.Document.Conformance"/> is not
    /// <see cref="VellumPdf.Document.PdfConformance.None"/>, each element whose style selects one
    /// is listed in <see cref="VellumPdf.Layout.Document.Diagnostics"/> as
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.UnembeddedFont"/>, once per element and
    /// font, and the save still succeeds. With
    /// <see cref="VellumPdf.Layout.Document.StrictDiagnostics"/> set, either report refuses the
    /// save. <b>Do not pass</b> a Standard 14 font under either claim. A later major version
    /// refuses text the font cannot draw, and a Standard 14 font, under either claim.</para>
    /// <para>A <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses a Standard-14 value the
    /// enumeration does not name, Symbol and ZapfDingbats from its constructor, with
    /// <see cref="ArgumentException"/>, and under a conformance claim its save refuses a font that
    /// is not embedded.</para>
    /// </remarks>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from <see cref="VellumPdf.Layout.Document.Save(System.IO.Stream)"/> and the other
    /// save overloads, not from this property, when the reference holds a <see cref="Standard14"/>
    /// value the enumeration does not name and the font is selected on a page.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from the save, not from this property, when text in this style holds an unpaired
    /// surrogate and is measured in an embedded font. An unpaired surrogate is a UTF-16 code unit
    /// from U+D800 to U+DFFF without its partner. The built-in elements measure their text during
    /// layout, and a running band can measure part of its template that it then does not draw. Text
    /// drawn without being measured, as a custom renderer can draw it, has the surrogate replaced
    /// by U+FFFD instead. <c>ParamName</c> is <c>s</c>. A pair split between two runs of a
    /// paragraph that share one style instance is joined and measured as a pair, so it saves; split
    /// between runs of different instances, each half is unpaired and the save throws.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, when
    /// <see cref="VellumPdf.Layout.Document.StrictDiagnostics"/> is set and text in this style is
    /// written as glyph 0, or the style selects a Standard 14 font under a conformance claim; see
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.NotdefGlyph"/> and
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.UnembeddedFont"/>.
    /// It is also raised then, under PDF/A-2a, for a private-use character with no
    /// <see cref="VellumPdf.Layout.Elements.TextRun.ActualText"/>
    /// (<see cref="VellumPdf.Layout.LayoutDiagnosticCode.PrivateUseWithoutActualText"/>).
    /// </exception>
    public FontReference FontRef { get; init; } = Standard14.Helvetica;

    /// <summary>
    /// Convenience accessor for the Standard-14 font value.
    /// Valid only when <see cref="FontRef"/> is not an embedded font.
    /// Preserved for backward compatibility with existing code.
    /// </summary>
    /// <remarks>
    /// An invalid read is not refused. On an embedded <see cref="FontRef"/> the getter
    /// returns <see cref="Standard14.Helvetica"/>, because that is what
    /// <see cref="FontReference.Standard14"/> returns on an embedded reference. Check
    /// <see cref="FontReference.IsEmbedded"/> first.
    /// <para>Setting it replaces <see cref="FontRef"/>, and initialisers run in the order
    /// written. <c>{ FontRef = handle, Font = Standard14.Courier }</c> ends in Courier, and the
    /// reverse order ends in the embedded font. Set one of the two, not both.</para>
    /// </remarks>
    /// <exception cref="IndexOutOfRangeException">
    /// Raised from a later save, as described on <see cref="FontRef"/>, when set to a value the
    /// enumeration does not name.
    /// </exception>
    public Standard14 Font
    {
        get => FontRef.Standard14;
        init => FontRef = value;
    }

    /// <summary>
    /// The font size in points. Defaults to 12. Must be a finite number.
    /// </summary>
    /// <remarks>
    /// A non-finite size is refused. On a paragraph or heading style,
    /// <see cref="Document.Save(System.IO.Stream)"/> throws <see cref="InvalidOperationException"/>
    /// naming the run and the size. Every height in a layout is derived from the font size, so a
    /// non-finite size leaves nothing that can be measured or placed. A
    /// <see cref="VellumPdf.Layout.Elements.RunningBand"/> style takes a band-specific route
    /// instead, detailed on the exception tags below.
    /// <para>Each paragraph run, and a heading's text, is checked when it holds a character other
    /// than white space. The no-break spaces U+00A0, U+202F and U+2007 count as such characters; a
    /// tab and other white space do not. A table cell or list item is checked whatever its text holds.
    /// With <see cref="VellumPdf.Layout.Document.KeepSpacesInTheirRun"/> a run of white space alone between two
    /// words is checked as well.</para>
    /// <para>A <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses a size that is not
    /// finite, is below 0.000005 or is above 1e30 from its constructor, with
    /// <see cref="ArgumentException"/>, not from the save.</para>
    /// <para><b>Attention</b>: a size of zero or less is <b>not</b> refused. It reaches the content
    /// stream as a font operator that readers accept, so you still get a document. At zero the
    /// text is invisible. Below zero the glyphs are inverted. If you do not want either, check the
    /// value before you set it. A later major version will reject both.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from a save rather than from this property, when a checked size is not finite (see
    /// the remarks), or when a finite size makes the element too tall for the content area. On a
    /// paragraph style the message names the run and the size, as <c>"A paragraph run"</c>. A
    /// <see cref="VellumPdf.Layout.Elements.Heading"/> reports as <c>"A heading"</c> and a list item,
    /// or the marker laid out with it, as <c>"A list item"</c>. On a table-cell style the message names
    /// the row and cell instead.
    /// <para>On a <see cref="VellumPdf.Layout.Elements.RunningBand"/> style, which message fires
    /// depends on the band and on whether
    /// <see cref="VellumPdf.Layout.Elements.RunningBand.Height"/> is set. Measured with
    /// <c>Height</c> left null, across all six combinations of the three non-finite sizes and the
    /// two bands: <c>NaN</c> gives the band-detailed too-tall message on both bands, naming both
    /// bands and showing which one's height reads <c>NaN</c>, but never the font size. Negative
    /// infinity names the footer band and the size, but on a header it meets the page-continuation
    /// cap and names neither. A fixed <c>Height</c> moves the throw to the band's own draw step,
    /// naming the band and the size, in five of the six. The exception is a footer whose font size
    /// is negative infinity, which gives the same message and type whether <c>Height</c> is fixed
    /// or null.</para>
    /// <para>The finite-size boundary is a property of the page, not of the value. Measured on a
    /// footer, <c>Height</c> null, A4, default 72pt margins: the last size that does not throw is
    /// 566, and 567 through 578 throw this exception as the content area shrinks toward zero. A
    /// different page moves both figures, so do not carry either to a different page.</para>
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from a save when this style belongs to a
    /// <see cref="VellumPdf.Layout.Elements.RunningBand"/> whose
    /// <see cref="VellumPdf.Layout.Elements.RunningBand.Height"/> is left null, and a
    /// sufficiently large size inflates the band's effective height until the page's content area
    /// has no positive size left. Measured on a footer, that is <b>579</b> upward, and positive
    /// infinity is the far end of the same range. The message names the content area, not the
    /// font size. A fixed <c>Height</c> routes positive infinity to
    /// <see cref="InvalidOperationException"/> instead, described above, because the height no
    /// longer depends on the font size.
    /// </exception>
    public double FontSize { get; init; } = 12;

    /// <summary>
    /// The line leading in points; 0 (the default) means auto, which is the font size times 1.2.
    /// </summary>
    /// <remarks>
    /// Any value at or below zero selects the automatic leading. There is therefore no way to
    /// ask for lines that overlap exactly.
    /// <para>A <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses a non-finite leading
    /// from its constructor, with <see cref="ArgumentException"/>. Zero and negative still mean
    /// automatic.</para>
    /// <para>A non-finite value is <b>not</b> refused, and it does not reach the content stream
    /// either. The page is emitted with the text placed as though you had asked for automatic
    /// leading. A later major version will reject it.</para>
    /// <para>A large finite value reaches the generic too-tall exception on its own, with no band
    /// involved: the content
    /// area stays the size the page and margins make it, and the element outgrows it. On a
    /// <see cref="VellumPdf.Layout.Elements.RunningBand"/> style whose
    /// <see cref="VellumPdf.Layout.Elements.RunningBand.Height"/> is left null the content area
    /// does shrink as well, since <see cref="EffectiveLeading"/> also feeds the band's own height,
    /// so a band reaches the throw from both directions at once. Header and footer take the same
    /// route at the same value: the magnitude decides, not which band the style is attached
    /// to.</para>
    /// <para>Every numeric boundary here is a property of the page, not of the value. Measured on
    /// a footer, <c>Height</c> null, A4, default 72pt margins: the last leading that does not
    /// throw is <b>679</b>. From 680 through 693 the leading throws
    /// <see cref="InvalidOperationException"/> while the content area shrinks from 13.9pt to
    /// 0.9pt, and every finite value from 694 up throws <see cref="ArgumentException"/> once the
    /// content area itself goes non-positive. Positive infinity is the exception: being
    /// non-finite it falls through to automatic leading, as the paragraph above says, and throws
    /// nothing. On a 300 by 300pt page with 10pt margins the first throwing leading is <b>262</b>,
    /// not 694, so do not carry either figure to a different page. A fixed <c>Height</c> avoids
    /// both routes through the band, since the band's height then stops depending on the
    /// leading.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from a save rather than from this property, when the leading is large enough on its
    /// own that the page's content area is left positive but too small for the element. A
    /// <see cref="VellumPdf.Layout.Elements.RunningBand"/> style whose
    /// <see cref="VellumPdf.Layout.Elements.RunningBand.Height"/> is left null reaches the same
    /// exception the other way round, by shrinking that area through the band's height.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from a save when this style belongs to a
    /// <see cref="VellumPdf.Layout.Elements.RunningBand"/> whose
    /// <see cref="VellumPdf.Layout.Elements.RunningBand.Height"/> is left null, once the leading
    /// is large enough that the content area has no positive size left. Not reachable without a
    /// band: a page's margins do not move when a plain paragraph's leading grows, so the leading
    /// alone cannot drive the content area to zero, the way a band's height drives it. The message
    /// names the content area, not the leading.
    /// </exception>
    public double Leading { get; init; } = 0;  // 0 = auto (font-size * 1.2)

    /// <summary>The text colour. Defaults to <see cref="ColorRgb.Black"/>.</summary>
    /// <remarks>
    /// Stored as given. Channels are not clamped. A channel that is not finite is refused
    /// where it is written; see <see cref="Document"/> and <see cref="ColorRgb"/>. In a paragraph
    /// run, a heading, a list item or a table cell's own style that draws text, the element's own
    /// check names it. On a running band, and on a band that draws nothing, <see
    /// cref="VellumPdf.Canvas.PdfCanvas"/> decides: it refuses the value when the band is drawn,
    /// and an empty template writes no colour. <b>Do not pass</b> a non-finite channel: 3.0 refuses
    /// it. A <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses a channel that is not a
    /// number from 0 to 1 from its constructor, with <see cref="ArgumentException"/>. A table cell
    /// built from runs has its own colour check in its constructor; see the constructor of
    /// <see cref="VellumPdf.Layout.Elements.Table.Cell"/> that takes runs.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from a save, when a channel is <c>NaN</c> or infinite on a paragraph run, heading, list
    /// item or table cell style that draws text. The message names the element and the channel. A
    /// finite channel outside 0 to 1 is not refused there. A table cell built from runs has its
    /// own colour check in its constructor; see the constructor of
    /// <see cref="VellumPdf.Layout.Elements.Table.Cell"/> that takes runs.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from a save, when a channel is <c>NaN</c> or infinite on a running band that is drawn.
    /// The message says PDF does not support NaN or Infinity as a real number. It is also raised
    /// from the constructor of <see cref="VellumPdf.Layout.Elements.Preformatted"/>, for a channel
    /// that is not a number from 0 to 1.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from the constructor of <see cref="VellumPdf.Layout.Elements.Table.Cell"/> that takes
    /// runs, not from this accessor, for the runs that constructor checks; see it.
    /// </exception>
    public ColorRgb Color { get; init; } = ColorRgb.Black;

    /// <summary>
    /// The resolved leading: <see cref="Leading"/> when it is a positive finite number, otherwise
    /// the font size times 1.2.
    /// </summary>
    /// <remarks>
    /// The finiteness test is not decoration. A NaN leading fails <c>&gt; 0</c> and always fell
    /// through to the font size, but a positive-infinity leading passed it, making every height
    /// derived from it infinite, so the element reported that it could never fit and the caller was
    /// told their page was too small. Treating every non-finite leading as automatic removes that
    /// without refusing anything that used to render.
    /// </remarks>
    public double EffectiveLeading =>
        Leading > 0 && double.IsFinite(Leading) ? Leading : FontSize * 1.2;

    /// <summary>
    /// When non-null, text drawn in this style is a /Link annotation pointing to this URI. Use a
    /// full URI string (e.g. "https://example.com").
    /// </summary>
    /// <remarks>
    /// <b>Attention</b>: the string is not validated. Empty and <c>not a uri</c> are written into a
    /// <c>/URI</c> action as given, and so is an absolute URI of any scheme, such as
    /// <c>javascript:alert(1)</c>. Non-ASCII characters are percent-encoded as UTF-8, and an
    /// unpaired surrogate becomes U+FFFD first.
    /// <para><b>A band link is not written under a PDF/UA-1 claim.</b> A table cell given this style
    /// through <see cref="VellumPdf.Layout.Elements.Table.Cell.Style"/> or
    /// <see cref="VellumPdf.Layout.Elements.Table.TableElement.DefaultCellStyle"/> links each line it
    /// draws, over the width <see cref="MeasureString"/> gives that line, cut to the cell. A running
    /// band given this style links the text it draws, over the height of the band, once per page. A
    /// line of only spaces, a band of only white space and a band that draws no text write no link and
    /// report nothing. In a document whose <c>Conformance</c> is PDF/UA-1 a band link would be
    /// untagged, so it is left out, the text is drawn, and the save reports
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.LinkNotWritten"/>, which
    /// <see cref="VellumPdf.Layout.Document.StrictDiagnostics"/> refuses. Under that claim the link of a
    /// string cell whose text and URI are both blank (empty, or only white space and control characters)
    /// is left out, and each line the cell draws inside itself, with a width, counts in that report. A cell whose text is empty, or
    /// only ordinary spaces, tabs and line breaks, draws no line and reports nothing. With a URI that is not blank, a cell of only spaces, wide ones such as U+2003
    /// included and no-break spaces (U+00A0) aside, gets no link and nothing reports it. A context with no page, and
    /// a rectangle that would be written with a value that is not finite, write no string cell or band
    /// link without that claim and report nothing. A link in a paragraph, heading or list item is
    /// written whatever the conformance, and a context with no page makes it throw
    /// <see cref="ArgumentNullException"/>. <b>Do not pass</b> this style to a band of a PDF/UA-1
    /// document, or rely on a cell or band link that is dropped without a report; 3.0 refuses both
    /// where the style is set.</para>
    /// <para>The style of a cell built from runs does not style those runs, so this property on a
    /// cell's style links a string cell only; a cell built from runs is linked by the runs' own
    /// styles, as <see cref="VellumPdf.Layout.Elements.Table.Cell"/> says. In a list item the
    /// marker is linked as well as the text, except a marker drawn as a path, and
    /// <see cref="VellumPdf.Layout.Elements.ListStyle.UnorderedNone"/> has no marker to link.</para>
    /// <para>Under PDF/UA-1 a link in a paragraph, heading, list item, table cell, caption, note block
    /// or anchored block is tagged. The linked text is held in a <c>Link</c> element inside the
    /// element of the text (a list marker that links has its own in the <c>Lbl</c>), with one
    /// annotation for each link on each page, whose <c>/Contents</c> is the linked text, a run's
    /// <see cref="Elements.TextRun.ActualText"/> read in its place, or the URI
    /// or anchor name when that text is blank. A list marker is described by its item's text. A link that wraps is one annotation on each of its
    /// pages, and <c>/QuadPoints</c> gives the area on each line; <b>a viewer that ignores
    /// <c>/QuadPoints</c> makes the whole bounding rectangle clickable</b>, text between the pieces
    /// included. A table cell's annotation and its <c>Link</c> cover what is inside the cell; a link
    /// that lies wholly outside its cell gets neither.</para>
    /// <para>Without a PDF/UA-1 claim a link is written untagged and without an alternate
    /// description, and no exception reports it. A link whose rectangle misses the page is
    /// exempt: clause 7.18.1 lifts the requirements of clause 7.18 for it, and the library counts a rectangle that
    /// only touches the edge as outside. On a
    /// justified line, in a standard-14 or an embedded face, the link's rectangle starts where the linked text's first glyph is drawn and ends
    /// where the text that follows it on the line starts, spaces stretched included, or, when the
    /// linked text closes the line, where its last glyph ends. A space that closes the linked run
    /// is inside the rectangle, and so is the stretch after it. A run that draws no glyph gets no
    /// annotation. A link run that opens the line at a tab stop covers the space the tab is drawn
    /// as, in a standard-14 or an embedded face. A link on a run of only spaces or tabs that does
    /// not open a line takes no rectangle, because those spaces are drawn in the style of the run
    /// before them. With
    /// <see cref="VellumPdf.Layout.Document.KeepSpacesInTheirRun"/> such a run is drawn in its own style, and it
    /// takes a rectangle only beside text with the same target. A link on a leading tab with no
    /// stop to its right takes none either, because
    /// the space is dropped at the start of a line. A line that is not justified, and the last line
    /// of a justified paragraph, use the unstretched widths they are drawn with.</para>
    /// <para>Do not pass a value that is not an absolute URI. A later major version will refuse
    /// one.</para>
    /// <para>A <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses any value from its
    /// constructor, with <see cref="ArgumentException"/>.</para>
    /// <para><b>Under a PDF/A-2 claim a URI over 32,767 bytes as written, which is percent-encoded, is refused by the
    /// save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the save, not from this property, under a PDF/A-2
    /// claim, for the URI over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="Document.Save(System.IO.Stream)"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property. When <see cref="Document.StrictDiagnostics"/> is set, it is raised for a
    /// link that is left out under a PDF/UA-1 claim. Whether or not it is set, it is
    /// raised for a style that also sets <see cref="LinkAnchor"/>, and, under a PDF/UA-1 claim, for
    /// a tagged link that has no description (ISO 14289-1, 7.18.5): its drawn text is blank, or for a
    /// list marker the item's text is, and the URI is empty or only white space and control
    /// characters. It is refused while it is drawn,
    /// and the document cannot be saved again. Give it text or a URI that is not blank, or remove it.
    /// Such a link that lies wholly outside the page
    /// is not refused (ISO 14289-1, 7.18.1), nor is one that only touches the edge, which the library counts
    /// as outside. Nor is the link of
    /// a string cell whose text and URI are both blank: that link is left out, and reported for each line
    /// the cell draws inside itself with a width.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when linked text of a paragraph, heading, list item or cell run, or under
    /// a PDF/UA-1 claim of a string cell, is placed at a non-finite position, for example through a bottom of negative infinity in a
    /// renderer's result (see <see cref="LayoutResult.Full"/>). The link's rectangle is written
    /// outside the content stream, and the save refuses a non-finite coordinate there. Without a
    /// link, the same paragraph or list-item text saves. A heading placed at a non-finite height
    /// throws either way, from its bookmark; see
    /// <see cref="VellumPdf.Layout.Elements.Heading.Margins"/>.
    /// </exception>
    public string? LinkUri { get; init; }

    /// <summary>
    /// When non-null, text in this style links to the anchor of that name: the page and position of
    /// the element whose <c>Anchor</c> property holds the name, or of the run whose
    /// <see cref="Elements.TextRun.Anchor"/> does.
    /// </summary>
    /// <remarks>
    /// <b>A name no element or run holds is refused.</b> <see cref="Document.Save(System.IO.Stream)"/>
    /// throws <see cref="InvalidOperationException"/> naming the anchor and the style's site before
    /// any layout runs, so the document can still be saved once the name is fixed. So does a style
    /// that sets both this and <see cref="LinkUri"/>, and, when the document's <c>Conformance</c>
    /// is PDF/UA-1, a style with this set on a running band, whose
    /// links need a Link structure element the library does not write there (#550); a table of
    /// contents and an index are refused too. PDF/A-2a and PDF/A-2u accept the link. A name only an item
    /// below the second level of a list holds, itself or through a run, is refused too when that
    /// item is not drawn, and
    /// <see cref="Elements.ListItem.Anchor"/> says when that is, and when it is refused. An
    /// anchor whose element or line the layout does not draw is refused after the layout, and the
    /// document cannot be saved again; <see cref="Elements.TextRun.Anchor"/> lists the lines.
    /// <para><b>The save checks every style an element of the document holds</b>, wherever it sits
    /// (a band's logo image, including its caption, is not an element; see
    /// <see cref="VellumPdf.Layout.Elements.BandZone.Image"/>) and whether or not the layout draws
    /// it; a style that is checked and not drawn writes no
    /// link. The one style it cannot check is a style held inside a renderer of yours. A link such
    /// a renderer draws to a name no element or run holds is refused
    /// where it registers the link, after the layout started, and the document cannot be saved
    /// again. <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses a style with this set
    /// from its constructor, with <see cref="ArgumentException"/>.</para>
    /// <para>The link is written as a named destination, <c>/Dest (name)</c>, and not as a GoTo
    /// action, because ISO 32000-1, 12.6.4.2 prefers the direct form. It covers the text the way a
    /// <see cref="LinkUri"/> does, in a paragraph, a heading, a list item (the marker included, with the exceptions <see cref="LinkUri"/> names), a
    /// string cell, a run of a cell built from runs, and a running band.</para>
    /// <para>The name is held as written; see the <c>Anchor</c> property of the element for what a
    /// name may contain. A name is not checked here.</para>
    /// <para>Under PDF/UA-1 the linked text is a <c>Link</c> element. The library cannot tell whether
    /// your link cites a place in the document, so it writes no <c>Reference</c> element (ISO 14289-1,
    /// 7.9). A link of yours directly before or after a reference run to the same anchor, or with only
    /// white space between, is one <c>Link</c> with it and stands in its <c>Reference</c>.</para>
    /// <para><b>Do not use</b> a link of your own for a cross-reference under that claim: use
    /// <see cref="Elements.TextRun.PageReference(string, TextStyle)"/>,
    /// <see cref="Elements.TextRun.HeadingReference(string, TextStyle, bool)"/> or
    /// <see cref="Elements.TextRun.CaptionReference(string, TextStyle, bool)"/>.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, for the refusals above.
    /// Also raised, before any layout and in every document, when the name starts with
    /// <c>_vellum-</c>, which the library keeps for the destinations it generates; the message names
    /// the element.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from the constructor of <see cref="VellumPdf.Layout.Elements.Preformatted"/>, not
    /// from this property, and from the save when linked text is placed at a non-finite position;
    /// see <see cref="LinkUri"/>.
    /// </exception>
    public string? LinkAnchor { get; init; }

    // An empty array literal is Array.Empty, which needs no static field: TextStyle.Default is
    // built before any field declared below it.
    private EmbeddedFontHandle[] _fallbackFonts = [];
    private IReadOnlyList<EmbeddedFontHandle> _fallbackView = [];

    /// <summary>The most entries <see cref="FallbackFonts"/> holds.</summary>
    internal const int MaxFallbackFonts = 64;

    /// <summary>
    /// The embedded fonts that draw a character <see cref="FontRef"/> has no glyph for, tried in
    /// the order given. Empty by default.
    /// </summary>
    /// <remarks>
    /// <b>A list that is null, holds a null entry or holds more than 64 entries is refused from
    /// this accessor.</b> It throws <see cref="ArgumentNullException"/> for a null list and
    /// <see cref="ArgumentException"/> naming the index of a null entry or the length of a long
    /// list, with <c>ParamName</c> <c>value</c> in each case. The accessor stores a read-only copy,
    /// so changing the list you passed afterwards changes nothing.
    /// <para><b>The save refuses a style whose chain cannot be written correctly</b>, with the
    /// exceptions below, from the elements that hold the style before any layout runs, so the
    /// document stays saveable once the style is changed. That covers the styles of a string
    /// band and of each run of a zoned band, whether the band is the document's or a
    /// <see cref="VellumPdf.Layout.Elements.PageLabelRange"/>'s, and a cell's own style whether or
    /// not its text is built from runs. The items of a list are read as the paragraph below says.
    /// The text of a running band, a page reference's label and a renderer of yours that draws the
    /// style are checked as they are drawn, after the layout started, and the document cannot be
    /// saved again. The refusals are:
    /// an entry another document embedded, whether or not any character needs it;
    /// <see cref="FontRef"/> set to Symbol, ZapfDingbats or a Standard-14 value the enumeration does
    /// not name; and, under a PDF/A or PDF/UA claim, a Standard-14 <see cref="FontRef"/> (ISO
    /// 19005-2, 6.2.11.4.1; ISO 14289-1, 7.21.4.1), a character no font of the chain covers (ISO
    /// 19005-2, 6.2.11.8; ISO 14289-1, 7.21.8), U+0000, U+FEFF or U+FFFE under PDF/A-2u, PDF/A-2a
    /// or PDF/UA-1 (ISO 19005-2, 6.2.11.7.2; ISO 14289-1, 7.21.7), and a private-use character
    /// under PDF/A-2a in text that has no <see cref="Elements.TextRun.ActualText"/> (ISO 19005-2,
    /// 6.2.11.7.3). The private-use range is U+E000 to U+F8FF, U+F0000 to U+FFFFD and U+100000 to
    /// U+10FFFD.</para>
    /// <para><b>A list item is refused before the layout only where the save reads it.</b> The save
    /// reads the lists the document holds itself: a
    /// <see cref="VellumPdf.Layout.Elements.ListElement"/> added to the document, or a
    /// <see cref="VellumPdf.Layout.Rendering.ListRenderer"/> added to it directly. In each it reads
    /// the first two levels, and with <see cref="Document.DrawNestedListLevels"/> on also the items
    /// at levels 3 to 100, in reading order, up to the first 100,000 of them in that list. An item
    /// counts once for each path to it, and the children of an item with a null text are read. The
    /// walk below a second-level item does not read an item that is already on the path from that
    /// second-level item, so a loop ends where it comes back; the top-level item is not on that
    /// path. These items are read whether or not the document then lays the list out as its twin,
    /// which draws two levels, so a chain problem in a deep item is refused before any layout, even
    /// where the item is never drawn. An item at level 101 or deeper, after the 100,000th in its
    /// list, or already on its path, is not read: a list drawn with every level refuses it, and a
    /// twin saves with an uncovered character there. A list inside a renderer of yours is not read
    /// at any level. It is checked where it is drawn, which is its first two levels, so an
    /// uncovered character at level 3 or below in it is saved.</para>
    /// <para>Each Unicode scalar of the text is drawn by the first font of <see cref="FontRef"/>
    /// then this list whose cmap holds it, and by <see cref="FontRef"/> when none does. A scalar
    /// the primary reaches only through the stand-in glyph for U+202F or U+2007 does not count as
    /// covered by it, so a font later in the chain that holds the character draws it, and the
    /// primary's stand-in draws it when none does. Consecutive scalars of one font are one piece;
    /// <see cref="MeasureString"/> sums the pieces, and the pieces follow each other on the line
    /// without a repositioning, except in a PDF/A-2a file outside running bands: there the space
    /// after a word in a fallback font that has a space glyph is shown in that font, and the text
    /// matrix is set where the text after it starts. A word that mixes fonts is one word for the line
    /// breaks. Text extraction returns the characters, each font writing its own ToUnicode map.</para>
    /// <para>Without a claim, a character no font covers is drawn as glyph 0 by an embedded
    /// <see cref="FontRef"/> and as <c>?</c> by a Standard-14 one, and the save reports it as
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.NotdefGlyph"/> or
    /// <see cref="VellumPdf.Layout.LayoutDiagnosticCode.UnencodableCharacter"/> with the fonts
    /// tried.</para>
    /// <para>Not covered by this property: an entry equal to an earlier one or to
    /// <see cref="FontRef"/> is never reached, but it counts toward the 64 and is looked up; a
    /// combining mark whose base another font draws is positioned for that base, not for the mark's
    /// own font; a C0 or C1 control character, which a Standard-14 primary counts as covered; a
    /// font whose outlines the save refuses; a renderer of yours,
    /// which draws without this list; and <see cref="FontReference.MeasureString"/>, which measures
    /// one font. Line height comes from <see cref="FontSize"/> and <see cref="Leading"/>, and a
    /// zoned band's text box from <see cref="FontRef"/>, so a fallback font with a taller ascent
    /// is placed on the primary's baseline and box. A variable font is drawn and measured at its
    /// default instance. An entry must be an embedded font: the library does not embed the
    /// Standard 14 fonts, and under a claim an unembedded font fails ISO 19005-2, 6.2.11.4.1 and
    /// ISO 14289-1, 7.21.4.1, which require every font used to be embedded.</para>
    /// <para>A <see cref="VellumPdf.Layout.Elements.Preformatted"/> refuses a style with a
    /// non-empty list from its constructor.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// Raised from this accessor, not from the save, when the list is null. <c>ParamName</c> is
    /// <c>value</c>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised from this accessor when an entry is null or the list holds more than 64 entries, with
    /// <c>ParamName</c> <c>value</c>, and from the save, with <c>ParamName</c>
    /// <c>FallbackFonts</c>, when an entry belongs to another document.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save and the other save overloads, not from this accessor, for the
    /// refusals in the remarks, except the entry of another document.
    /// </exception>
    public IReadOnlyList<EmbeddedFontHandle> FallbackFonts
    {
        get => _fallbackView;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count > MaxFallbackFonts)
                throw new ArgumentException(
                    $"A style takes at most {MaxFallbackFonts} fallback fonts, and the list holds {value.Count}.",
                    nameof(value));
            var copy = new EmbeddedFontHandle[value.Count];
            for (var i = 0; i < copy.Length; i++)
                copy[i] = value[i]
                    ?? throw new ArgumentException($"The fallback font at index {i} is null.", nameof(value));
            _fallbackFonts = copy;
            _fallbackView = Array.AsReadOnly(copy);
        }
    }

    /// <summary>The chain as the array the layout reads; never null, never changes.</summary>
    internal EmbeddedFontHandle[] FallbackFontArray => _fallbackFonts;

    /// <summary>True when <see cref="FallbackFonts"/> holds an entry.</summary>
    internal bool HasChain => _fallbackFonts.Length != 0;

    /// <summary>
    /// The replacement of the run this copy draws; null on a style the caller made.
    /// </summary>
    internal RunReplacement? Replacement { get; private init; }

    /// <summary>
    /// A copy of this style for one run that carries <see cref="Elements.TextRun.ActualText"/>. It
    /// copies every public property that can be set.
    /// </summary>
    internal TextStyle WithReplacement(string actualText) => new()
    {
        FontRef = FontRef,
        FontSize = FontSize,
        Leading = Leading,
        Color = Color,
        LinkUri = LinkUri,
        LinkAnchor = LinkAnchor,
        _fallbackFonts = _fallbackFonts,
        _fallbackView = _fallbackView,
        IsCitation = IsCitation,
        LabelLanguage = LabelLanguage,
        Replacement = new RunReplacement(actualText),
    };

    /// <summary>
    /// True on the style a page, heading or caption reference draws its label in. The link such a
    /// label makes is a citation, which PDF/UA-1 tags as a <c>Reference</c> (ISO 14289-1, 7.9).
    /// </summary>
    internal bool IsCitation { get; private init; }

    /// <summary>
    /// Set on the style of a label that has words in a language of their own: a heading reference
    /// with the title has the heading's <c>Language</c>, empty when it has none; a caption
    /// reference that prints a caption's own word has that caption's <c>Language</c>, empty when it
    /// has none. The empty string, for the document's, is also on a caption reference that prints
    /// the counter's word, on the number in which a counter's word stands before the text of a
    /// caption with a language of its own, and on a heading number that holds the <c>Prefix</c> of
    /// the document's numbering in a heading with a <c>Language</c>. Null on every other style.
    /// </summary>
    internal string? LabelLanguage { get; private init; }

    /// <summary>A copy of a reference's linked style, or of a caption or heading number's style,
    /// which has no link, with <see cref="LabelLanguage"/> set.</summary>
    internal TextStyle WithLabelLanguage(string language) => new()
    {
        FontRef = FontRef,
        FontSize = FontSize,
        Leading = Leading,
        Color = Color,
        LinkAnchor = LinkAnchor,
        IsCitation = IsCitation,
        LabelLanguage = language,
        _fallbackFonts = _fallbackFonts,
        _fallbackView = _fallbackView,
    };

    /// <summary>
    /// A copy of this style that links to <paramref name="anchor"/>. It copies every public
    /// property that can be set, and clears <see cref="LinkUri"/>, which a link to an
    /// anchor replaces.
    /// </summary>
    internal TextStyle WithLinkAnchor(string anchor, bool isCitation = false) => new()
    {
        FontRef = FontRef,
        FontSize = FontSize,
        Leading = Leading,
        Color = Color,
        LinkAnchor = anchor,
        IsCitation = isCitation,
        _fallbackFonts = _fallbackFonts,
        _fallbackView = _fallbackView,
    };

    /// <summary>
    /// A copy of this style without a link: it copies every public property that can be set except
    /// <see cref="LinkUri"/> and <see cref="LinkAnchor"/>.
    /// </summary>
    internal TextStyle WithoutLink() => new()
    {
        FontRef = FontRef,
        FontSize = FontSize,
        Leading = Leading,
        Color = Color,
        _fallbackFonts = _fallbackFonts,
        _fallbackView = _fallbackView,
    };

    /// <summary>Measures a string using whichever font this style references.</summary>
    /// <remarks>
    /// With <see cref="FallbackFonts"/> the width is the sum of the widths of the pieces each font
    /// draws, every piece measured in its own font at <see cref="FontSize"/>.
    /// A null string throws <see cref="NullReferenceException"/> from the font metrics, not
    /// <see cref="ArgumentNullException"/>. A non-finite <see cref="FontSize"/> is multiplied
    /// through; this call does not refuse it. On an embedded font, measuring adds the characters to
    /// the font's subset; see <see cref="FontReference.MeasureString"/>.
    /// </remarks>
    /// <exception cref="NullReferenceException">
    /// <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The font is embedded and <paramref name="text"/> holds an unpaired surrogate, a UTF-16 code
    /// unit from U+D800 to U+DFFF without its partner. <c>ParamName</c> is <c>s</c>. A Standard-14
    /// font measures such text without an exception.
    /// </exception>
    public double MeasureString(string text) =>
        _fallbackFonts.Length == 0 ? FontRef.MeasureString(text, FontSize) : FontPieces.Measure(this, text);
}
