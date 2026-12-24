// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// An immutable run of text with a uniform style, used to compose mixed-style paragraphs.
/// </summary>
/// <remarks>
/// <b>A null text is refused.</b> The constructor throws <see cref="ArgumentNullException"/> naming
/// <c>Text</c>.
/// <para>A null style is stored, and refused where the paragraph is laid out, with <see
/// cref="ArgumentNullException"/> naming <c>Style</c>. It is refused only for a run that yields a
/// word, which is a character other than a space, a tab, a line break or another white-space
/// character; U+00A0, U+202F and U+2007 count as characters of a word. A run whose text is empty or
/// holds only those separators saves. <b>Do not pass a null style.</b> 3.0 refuses it from the
/// constructor, whatever the text. The saved cases are reported as <see
/// cref="LayoutDiagnosticCode.NullTextRunStyle"/> in <see cref="Document.Diagnostics"/>, and <see
/// cref="Document.StrictDiagnostics"/> refuses them.</para>
/// Refusals on size, leading, font and text colour are on <see cref="TextStyle"/> and are raised
/// from the save, except for the colour check that the constructor of <see
/// cref="VellumPdf.Layout.Elements.Table.Cell"/> that takes runs makes itself; see that
/// constructor. A space is drawn between this run and the next only where the text has a space,
/// tab, line break or other white-space character, except the no-break spaces, at the boundary.
/// Without one, the two runs hold one word; see <see cref="Paragraph"/>.
/// <para>A run can name the place it is drawn, so that a link or a page reference lands on a word
/// inside a paragraph; see <see cref="Anchor"/>, which also says what it refuses.</para>
/// </remarks>
/// <exception cref="ArgumentNullException">
/// The text is <see langword="null"/>. <c>ParamName</c> is <c>Text</c>, the name of the
/// constructor's parameter. A null style raises it from the save, not from the constructor, when the
/// run yields a word; <c>ParamName</c> is <c>Style</c>, and the document cannot be saved again.
/// </exception>
/// <exception cref="ArgumentException">
/// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from
/// the constructor, when the text holds an unpaired surrogate and is measured in an embedded font;
/// see <see cref="TextStyle.FontRef"/>. A pair split between this run and the next is joined, and
/// does not throw, when both runs share one style instance.
/// </exception>
/// <exception cref="InvalidOperationException">
/// Raised from <see
/// cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from the constructor,
/// when the style's size or leading is refused, or a channel of its text colour is not finite. A
/// table cell built from runs has its own colour check in its constructor; see the constructor of
/// <see cref="VellumPdf.Layout.Elements.Table.Cell"/> that takes runs. See <see
/// cref="TextStyle.FontSize"/>, <see cref="TextStyle.Leading"/> and <see cref="TextStyle.Color"/>.
/// It is also raised, with <see cref="Document.StrictDiagnostics"/> set, when the run has a null
/// style and yields no word; see <see cref="LayoutDiagnosticCode.NullTextRunStyle"/>. Text in this
/// run that its font cannot encode makes a strict save throw the same way; see <see
/// cref="TextStyle.FontRef"/>.
/// </exception>
/// <exception cref="ArgumentOutOfRangeException">
/// Raised from the constructor of <see cref="VellumPdf.Layout.Elements.Table.Cell"/> that takes
/// runs, not from this constructor, for the runs that constructor checks; see it.
/// </exception>
/// <exception cref="IndexOutOfRangeException">
/// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from
/// the constructor, when the style holds a <see cref="VellumPdf.Fonts.Standard14"/> value the
/// enumeration does not name and the font is selected on a page; see
/// <see cref="TextStyle.FontRef"/>.
/// </exception>
public sealed class TextRun(string Text, TextStyle Style)
{
    /// <summary>The run's text.</summary>
    /// <remarks>
    /// <b>Never null; the constructor refuses a null.</b> See the type remarks.
    /// </remarks>
    /// <inheritdoc cref="Heading.Text" path="/exception[@cref='T:System.ArgumentException']"/>
    public string Text { get; } = Text ?? throw new ArgumentNullException(nameof(Text));

    /// <summary>The run's text style.</summary>
    /// <remarks>
    /// Null when the constructor was given a null; see the type remarks for when that is refused.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when the run's text holds an unpaired surrogate and is measured in an
    /// embedded font; see <see cref="TextStyle.FontRef"/>.
    /// </exception>
    /// <inheritdoc cref="Heading.Style" path="/exception[@cref='T:System.InvalidOperationException' or @cref='T:System.IndexOutOfRangeException']"/>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, when <see cref="Document.StrictDiagnostics"/>
    /// is set and this style is null on a run that yields no word, which saves otherwise; see
    /// <see cref="LayoutDiagnosticCode.NullTextRunStyle"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from
    /// the constructor or this property, by the layout of the paragraph that holds the run, when the run
    /// has text that yields a word (a non-white-space character, U+00A0 included). <c>ParamName</c> is
    /// <c>Style</c>. A run with empty or white-space-only text saves.
    /// </exception>
    public TextStyle Style { get; } = Style;

    private const int MaxActualTextLength = 16_381;

    private readonly string? _actualText;

    /// <summary>
    /// Text that stands for what this run draws, for a reader that extracts or speaks the text:
    /// written as the <c>/ActualText</c> of the run (ISO 32000-1, 14.9.4). <see langword="null"/>,
    /// the default, writes none.
    /// </summary>
    /// <remarks>
    /// <b>Refused by this <c>init</c> accessor, with <see cref="ArgumentException"/>:</b> an empty
    /// string; a private-use character (U+E000 to U+F8FF, U+F0000 to U+FFFFD, U+100000 to
    /// U+10FFFD); a control character other than tab, line feed and carriage return; U+FEFF and
    /// U+FFFE; an unpaired surrogate; more than 16,381 UTF-16 code units; and any value on a run
    /// whose <see cref="Text"/> draws no character.
    /// <para>The page shows <see cref="Text"/> and is measured by it. A run with a replacement is
    /// wrapped as a run with a style instance of its own, so it is not kerned with its
    /// neighbours. A run that is split over pages writes the replacement on the first and an empty
    /// one on each later page. A renderer you construct to start after the run's first line writes
    /// only empty ones, so what it draws of the run adds nothing to the extracted text.</para>
    /// <para>Under PDF/A-2a a private-use character needs a replacement (ISO 19005-2, 6.2.11.7.3);
    /// without one the save reports <see cref="LayoutDiagnosticCode.PrivateUseWithoutActualText"/>,
    /// or throws when the style has <see cref="TextStyle.FallbackFonts"/>.
    /// A heading's bookmark title and a band's <c>{chapter}</c> are read from the replacement,
    /// unless <see cref="Heading.BookmarkTitle"/> is set. Its table of contents line and a heading
    /// reference with a title write it as the heading does. <see cref="Heading.Text"/> and
    /// <see cref="Paragraph.Text"/> keep <see cref="Text"/>.</para>
    /// <para><b>A link may get several annotations.</b> Where no <c>Link</c> element is written,
    /// as in a file with no PDF/UA-1 claim, a replaced run is drawn apart from the linked text
    /// round it and has an annotation of its own. The same holds for the title that
    /// a heading reference or a contents line prints, when a run of the heading is replaced.</para>
    /// <para><b>A band zone refuses a replaced run that holds a token.</b> The
    /// <see cref="BandZone"/> constructor throws <see cref="ArgumentException"/> when such a run's
    /// text holds <c>{page}</c>, <c>{pages}</c>, <c>{chapter}</c> or <c>{rangepages}</c>, whether
    /// or not the band replaces that token, because the value would not follow the text printed
    /// there. Put the token in a run of its own.</para>
    /// <para><b>Do not pass</b> a description of the text, such as what a symbol means in a longer
    /// phrase: a reader reads this value in place of the run.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The value is one of those refused above.</exception>
    public string? ActualText
    {
        get => _actualText;
        init => _actualText = value is null ? null : CheckActualText(value, Text);
    }

    private static string CheckActualText(string value, string text)
    {
        if (value.Length == 0)
        {
            throw Refused(
                "TextRun.ActualText is empty, which would take the run out of the text a reader extracts. " +
                "Pass the replacement, or leave ActualText null.");
        }

        if (value.Length > MaxActualTextLength)
        {
            throw Refused(FormattableString.Invariant(
                $"TextRun.ActualText has {value.Length} UTF-16 code units; at most {MaxActualTextLength} are accepted. ") +
                "PDF/A-2 limits a string to 32767 bytes (ISO 19005-2, 6.1.13). Shorten it, or split the run.");
        }

        for (var i = 0; i < value.Length; i++)
        {
            int scalar = value[i];
            if (char.IsSurrogate(value[i]))
            {
                if (!char.IsHighSurrogate(value[i]) || i + 1 >= value.Length || !char.IsLowSurrogate(value[i + 1]))
                    throw RefusedAt(scalar, i, "an unpaired surrogate, which is not a character");
                scalar = char.ConvertToUtf32(value[i], value[i + 1]);
            }

            if (Rendering.FallbackChecks.IsPrivateUse(scalar))
            {
                throw RefusedAt(scalar, i,
                    "a private-use character, which has no meaning a reader knows and so replaces nothing " +
                    "(ISO 19005-2, 6.2.11.7.3 asks ActualText for such a character)");
            }

            if (scalar is 0xFEFF or 0xFFFE)
                throw RefusedAt(scalar, i, "a byte order mark or its reverse, which is not text");
            if (scalar <= 0xFFFF && char.IsControl((char)scalar) && scalar is not ('\t' or '\n' or '\r'))
                throw RefusedAt(scalar, i, "a control character other than tab, line feed and carriage return");
            if (scalar > 0xFFFF) i++;
        }

        foreach (var c in text)
        {
            if (c is not ('\n' or '\r') && !LayoutText.IsWordSeparator(c))
                return value;
        }

        throw Refused(
            "TextRun.ActualText is set on a run whose Text draws no character, so no text on the page can carry it. " +
            "Give the run its text, or leave ActualText null.");
    }

    private static ArgumentException RefusedAt(int scalar, int index, string what) => Refused(
        FormattableString.Invariant($"TextRun.ActualText holds U+{scalar:X4} at index {index}, {what}. Remove it."));

    private static ArgumentException Refused(string message) => new(message, nameof(ActualText));

    /// <summary>
    /// A name for the place where this run is drawn, so a link or a page reference can point at a
    /// word inside a paragraph and not only at the element that holds it. <see langword="null"/>,
    /// the default, names nothing.
    /// </summary>
    /// <remarks>
    /// <b>The name is one of the element anchors' names.</b> The rule, the order the destinations
    /// are written in, and the refusals of a name are those of <see cref="Paragraph.Anchor"/>, and
    /// <see cref="TextStyle.LinkAnchor"/> and <see cref="TextRun.PageReference(string, TextStyle)"/>
    /// resolve a run's name as they resolve an element's, in the passes that measure the document
    /// as well as in the one that draws it. A name held by a run and by an element, or by two
    /// runs, or by one run instance added in two places, is refused as two elements holding one
    /// anchor are.
    /// <para><b>A run's name is registered once, in the element the save finds the run in, and
    /// the destination is the first line that element draws the run on.</b> The save reads the
    /// paragraph, heading, list item, note block paragraph or table cell the document holds and
    /// records the run in that element instance. A line counts only when that same element
    /// instance is drawn with the run on it, by the document or by a renderer of yours. The first
    /// such line in drawing order is the destination, and the page a page reference prints and a
    /// link opens; every later line of that element, and every line of a copy of the run in
    /// another element, is ignored.</para>
    /// <para><b>The position is the line where the run's first word character is drawn.</b> The
    /// destination is on that line's page, at the top edge of the line and the left edge of the
    /// page. When the run wraps, or the paragraph splits across pages, it is written once, for the
    /// line the first character lands on. For a run on the first line of a paragraph, heading or
    /// list item that is the destination the element's own <see cref="Paragraph.Anchor"/> would
    /// write. A page reference to the name prints the page of that line, not the page the element
    /// starts on.</para>
    /// <para><b>A run that yields no word is a marker.</b> It is a run whose text is empty, or
    /// holds only white space, line breaks or tabs; a run of no-break spaces (U+00A0, U+202F,
    /// U+2007) draws a word and is not a marker. A marker lands on the line where the next word
    /// character after it is drawn, in this run's element or inside the same word, and on the last
    /// line of the element when none follows. It is never dropped. In a table cell the same holds
    /// for the cell: the next word character of the cell, or the cell's last line.</para>
    /// <para><b>The anchor changes nothing that is drawn.</b> Measurement, wrapping, the joining of
    /// runs that share a style instance, and the content streams are those of the same document
    /// without the name; only the named destinations differ.</para>
    /// <para><b>A run anchor is refused in three places.</b> A name outside the rule is refused by
    /// this <c>init</c> accessor. A run in a <see cref="BandZone"/> is refused by the constructor
    /// of the zone, because a band can be drawn on many pages and a name has one destination; a run
    /// that also has a link in its style gets the message for the link. A run in a table row that
    /// repeats as a header is refused by
    /// the save before any layout, because it would be drawn on every page. A name that is repeated
    /// is refused by the save before any layout as well, so the document can still be saved once it
    /// is fixed. A run anchor whose line no renderer draws, neither the document's nor one of
    /// yours, is refused after the layout, and the document cannot be saved again: a run in an item
    /// below the second level of a list that is not drawn with every level (see
    /// <see cref="ListItem.Anchor"/>), a run on a line before the start line of a
    /// <see cref="Rendering.ParagraphRenderer"/> you built, a run in a row before the start row of
    /// a <see cref="Rendering.Table.TableRenderer"/> you built, a run in an item before the start
    /// item of a <see cref="Rendering.ListRenderer"/> you built, a run in a cell that a row span
    /// pushes past the last column, and a run on a list line that the layout placed and the drawing
    /// left out.</para>
    /// <para><b>These are ignored, with no error:</b> a run in an element that the document does
    /// not hold and a renderer of yours draws, such as a paragraph, a table or a list held by a
    /// <see cref="Rendering.ParagraphRenderer"/>, <see cref="Rendering.Table.TableRenderer"/> or
    /// <see cref="Rendering.ListRenderer"/> you wrap, because the save does not read inside it.
    /// That holds when the document places a piece of the element itself, such as the split or
    /// the overflow your renderer hands back, and when the run instance is also in an element the
    /// document holds: only the registered element's lines count. The anchor of such an element
    /// is ignored in the same way when its name is a run's. Also ignored is an anchor on a run
    /// made by <see cref="PageReference(string, TextStyle)"/>, which has none. A run in a header
    /// row that is not the leading run of header rows draws once, as an ordinary row, and is
    /// accepted.</para>
    /// <para><b>Do not pass</b> a run anchor you expect a link or a page reference to resolve in
    /// an element that a renderer of yours draws, whatever the element. Today the name is ignored
    /// and a link to it is refused as naming no element or run, and a link to a run in an item below
    /// the second level that the document holds and a renderer of yours draws is refused as well,
    /// though the document without the link writes the name. 3.0 will refuse the anchor itself.</para>
    /// <para>The destination's top has the range <see cref="Paragraph.Anchor"/> states, and a
    /// value outside it is raised from the save as <see cref="ArgumentOutOfRangeException"/>
    /// naming <c>top</c>.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor when the name is empty, longer than 127 characters,
    /// or holds a character outside <c>A-Z a-z 0-9 . _ - :</c>. It is also raised from the
    /// constructor of <see cref="BandZone"/>, naming <c>runs</c>, for a run that has an anchor. It
    /// is also raised from the save, not from this property, as
    /// <see cref="ArgumentOutOfRangeException"/> naming <c>top</c>, when the destination's top is
    /// not finite or lies beyond the range of a PDF real, as <see cref="Paragraph.Anchor"/> states;
    /// the layout had started, so the document cannot be saved again.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, when another run or element holds the same name, when the run is in a
    /// repeating header row, or, after the layout, when its line is never drawn. Only the last
    /// leaves the document unable to be saved again.
    /// Also raised, before any layout and in every document, when the name starts with
    /// <c>_vellum-</c>, which the library keeps for the destinations it generates; the message names
    /// the element.
    /// </exception>
    public string? Anchor
    {
        get => _anchor;
        init => _anchor = AnchorNames.Validate(value);
    }

    private string? _anchor;

    /// <summary>
    /// A run that prints the page label of the page where the element whose <c>Anchor</c> is
    /// <paramref name="anchor"/> starts, or where the run whose <see cref="Anchor"/> it is is drawn,
    /// as <c>{page}</c> prints it in a running band, and links to that element or run.
    /// </summary>
    /// <remarks>
    /// <b>A name no element or run holds is refused.</b> <see cref="Document.Save(System.IO.Stream)"/>
    /// throws <see cref="InvalidOperationException"/> naming the anchor before any layout runs, so
    /// the document can still be saved once the name is fixed. The same save refuses the run for
    /// the reasons <see cref="TextStyle.LinkAnchor"/> gives (a style that also links
    /// elsewhere).
    /// <para>The label is the page's number, or its range's prefix and numeral once the document
    /// defines a page-label range. A forward reference is resolved by laying the document out until
    /// the labels stop changing, so the caller runs no second pass. The run is always a link to the
    /// anchor, drawn in <paramref name="style"/> with the link added; the style must not set
    /// <see cref="TextStyle.LinkUri"/> or <see cref="TextStyle.LinkAnchor"/>. <see cref="Text"/> is
    /// empty, so the label is in no <c>Paragraph.Text</c>, outline entry, bookmark title or
    /// <c>{chapter}</c>. The same instance in two places prints one label.</para>
    /// <para><b>Pagination that does not settle is refused once the layout has started.</b> The
    /// save measures the document at most five times before the pass that draws it, and throws
    /// <see cref="InvalidOperationException"/> while it measures: earlier when the labels of all
    /// references, taken together with those of an index in the document, are the labels of a pass
    /// two or more passes back, and at the fifth pass when they are still changing.</para>
    /// <para><b>A label that is empty or only white space is refused</b> once the labels settle,
    /// because it prints nothing. A reference in an item below the second level of a list is
    /// checked and not drawn unless <see cref="VellumPdf.Layout.Document.DrawNestedListLevels"/> is
    /// on, and then it is drawn, so the label can move its target and a pagination that does not
    /// settle is refused as it is at the first level.</para>
    /// <para>The document decides before any layout whether an element after a list can need about
    /// as many page continuations as one element may take, and no label is known then. It counts
    /// each reference as the longest prefix of the document's label ranges plus 16 characters,
    /// whatever the reference prints. An element whose text written out comes within that
    /// allowance, times the references it holds, of the limit can be treated as near it where the
    /// same text written out is not. A label longer than that bound, such as a letter style a long
    /// way in or a range that starts at a large first number, is counted at the bound.</para>
    /// <para><b>A reference held by a renderer the document did not add is refused after the
    /// layout</b>, naming the anchor, because the save does not look inside a renderer of yours and
    /// never resolves its label; see <see cref="Document.Add(IRenderer)"/>. Laid out outside a
    /// save, it is refused by the renderer's <c>Layout</c>. A document that holds a reference
    /// compares the drawing pass with the last measuring pass: a renderer of yours that answers
    /// differently on the later call makes the save throw <see cref="InvalidOperationException"/>
    /// naming a change of pagination, and after any layout refusal the document cannot be saved
    /// again. <b>Do not pass</b> one renderer that holds a reference to two documents at the same
    /// time: a renderer keeps the wrap it made from the labels it read.</para>
    /// <para>A style with <see cref="TextStyle.FallbackFonts"/> measures and draws the label through
    /// its chain. The label is not known before the layout, so under a claim its characters are
    /// checked as it is drawn, and a label the chain cannot draw correctly is refused after the
    /// layout started, which leaves the document unsaveable a second time.</para>
    /// <para>Under PDF/UA-1 the reference is a <c>Reference</c> element that holds its <c>Link</c>
    /// (ISO 14289-1, 7.9), one element also where a page end splits the label; a header row that
    /// repeats holds one on each page. A link of yours to the same anchor directly before or after
    /// it, or with only white space between, is in the same <c>Link</c> and <c>Reference</c>. A
    /// label that lies wholly outside its table cell gets neither element.</para>
    /// </remarks>
    /// <param name="anchor">The anchor to print the page of.</param>
    /// <param name="style">The style of the label.</param>
    /// <exception cref="ArgumentNullException"><paramref name="anchor"/> or
    /// <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="anchor"/> is empty, longer than 127
    /// characters, or holds a character outside <c>A-Z a-z 0-9 . _ - :</c>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this method, for the refusals above and for pagination that does not settle.
    /// Also raised, before any layout and in every document, when the name starts with
    /// <c>_vellum-</c>, which the library keeps for the destinations it generates; the message names
    /// the element.
    /// </exception>
    public static TextRun PageReference(string anchor, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(style);
        VellumPdf.Document.DestinationName.Validate(anchor, nameof(anchor));
        return new TextRun(string.Empty, style) { ReferenceAnchor = anchor };
    }

    /// <summary>
    /// A run that prints the automatic number of the heading holding <paramref name="anchor"/>, and
    /// optionally its title, and links to that heading.
    /// </summary>
    /// <remarks>
    /// The label is the number without <see cref="HeadingNumbering.Suffix"/>, as in <c>1.2</c>, or,
    /// with <paramref name="includeTitle"/>, the number, <see cref="HeadingNumbering.TitleSeparator"/>
    /// and <see cref="Heading.Text"/>. It is fixed before any layout and does not change with the
    /// pagination. It links to the anchor as <see cref="PageReference(string, TextStyle)"/> does, in
    /// <paramref name="style"/> with the link added; it is a link under PDF/A and without a claim.
    /// <para><b>For a reference the save's walk reads, these are refused when the document is saved,
    /// before any layout, with <see cref="InvalidOperationException"/> naming the element that holds
    /// the run:</b> an anchor that starts with <c>_vellum-</c>, in every
    /// document, as for <see cref="PageReference(string, TextStyle)"/>; a document with no
    /// <see cref="Document.HeadingNumbering"/>; an anchor no element holds; an anchor held by an
    /// element that is not a <see cref="Heading"/>, or by a run inside one; a heading whose
    /// <see cref="Heading.Numbered"/> is false; and a run in the runs of any
    /// <see cref="Heading"/>, the target or another one, because <see cref="Heading.Text"/>, from
    /// which the outline title is built, is fixed when the heading is built and has no place for
    /// the label. Put the reference in a paragraph, a table cell or a list item. A <paramref name="style"/> that sets
    /// <see cref="TextStyle.LinkUri"/> or <see cref="TextStyle.LinkAnchor"/> is refused as for a page
    /// reference. The label is known before any layout, so a character of it that no font of the
    /// style's <see cref="TextStyle.FallbackFonts"/> chain covers is refused before any layout under a
    /// PDF/A claim, as the same character in a direct run is, and where the layout reads a direct
    /// run in that item (see <see cref="TextStyle.FallbackFonts"/>). When one reference meets two of
    /// these, the first is raised, in the order the table on <see cref="HeadingNumbering"/> gives.
    /// The same table gives the exception and the point of the save for these and for the
    /// refusals that come after the layout.</para>
    /// <para>The table on <see cref="HeadingNumbering"/> covers a reference in content the document
    /// lays out and draws with its own renderers. For a reference in a renderer of yours, or in
    /// content a renderer skips or does not draw, do not rely on whether the save refuses it, at
    /// which stage, or with which exception; see <see cref="Document.Add(IRenderer)"/>. One in an
    /// <see cref="AnchoredBlock"/> with <see cref="AnchoredBlock.IsArtifact"/> set is refused by the
    /// block before any layout. A <see cref="Rendering.DocumentRenderer"/> used without a
    /// <see cref="Document"/> has no <see cref="Document.HeadingNumbering"/> to read, so a heading
    /// reference in a <see cref="Rendering.ParagraphRenderer"/>, <see cref="Rendering.Table.TableRenderer"/>
    /// or <see cref="Rendering.ListRenderer"/> that it draws whole is refused for that, before the
    /// layout.</para>
    /// <para>The run is refused in a running band, as a page reference is, by the constructor of
    /// <see cref="BandZone"/>, as <see cref="ArgumentException"/> when the zone is built.</para>
    /// <para><b>The number is printed alone</b>, <c>A</c> or <c>A.1</c>, without
    /// <see cref="HeadingNumbering.Prefix"/>: the sentence supplies the word, as in "see appendix A".
    /// The number and the separator before a title are those of the run of the heading the anchor
    /// names; see <see cref="Heading.Numbering"/>.</para>
    /// <para>The text of a title is read from <see cref="Heading.Text"/>, so a page reference in the
    /// heading leaves the gap <see cref="Heading.BookmarkTitle"/> describes.</para>
    /// <para>Under PDF/UA-1 the reference is a <c>Reference</c> element that holds its <c>Link</c>
    /// (ISO 14289-1, 7.9), one element also where a page end splits the label; a header row that
    /// repeats holds one on each page. A link of yours to the same anchor directly before or after
    /// it, or with only white space between, is in the same <c>Link</c> and <c>Reference</c>. A
    /// label that lies wholly outside its table cell gets neither element.</para>
    /// <para>In a tagged document a label with the title is in the heading's
    /// <see cref="Heading.Language"/>, or in the <see cref="Document.Language"/> when the heading
    /// has none (ISO 14289-1, 7.2). Where the element that holds the label has another language,
    /// the label declares its own: on a <c>Span</c> sequence, or under PDF/UA-1 on a <c>Link</c>
    /// that holds nothing else. Nothing is declared when neither the heading nor the document
    /// sets a language, when the value is not a language tag by RFC 5646, or for a label without
    /// the title. <b>Do not</b> rely on this for a link of your own with the same words: the
    /// library declares no language for it.</para>
    /// </remarks>
    /// <param name="anchor">The <see cref="Heading.Anchor"/> of the heading.</param>
    /// <param name="style">The style of the label.</param>
    /// <param name="includeTitle">Whether the heading's text follows its number.</param>
    /// <exception cref="ArgumentNullException"><paramref name="anchor"/> or
    /// <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="anchor"/> is empty, longer than 127 characters, or holds a character outside
    /// <c>A-Z a-z 0-9 . _ - :</c>. It is also raised from
    /// <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from this
    /// method, in the cases the table on <see cref="HeadingNumbering"/> names. In content the
    /// table covers, after the layout, in two cases: <paramref name="includeTitle"/> is <see langword="true"/>, the text of the heading
    /// holds an unpaired surrogate, and <paramref name="style"/> measures it in an embedded font; or
    /// <paramref name="style"/> names an embedded font another document made, under a resource name
    /// this document does not define. Before any layout, for a fallback font another document
    /// embedded, where the walk reads the reference. In a renderer of yours it can be raised
    /// after the layout; do not rely on it, see <see cref="Document.Add(IRenderer)"/>.
    /// After the layout the document cannot be saved
    /// again. The method cannot refuse the title case, because which heading the anchor names is not
    /// known until the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this method, before any layout, for the refusals the remarks list except the band
    /// zone's and for the fallback-chain rows of the table on <see cref="HeadingNumbering"/>. After
    /// the layout, when <see cref="Document.StrictDiagnostics"/> turns a diagnostic of the label
    /// into a refusal. A reference in a renderer of yours can also be refused after the layout; do not
    /// rely on it, see <see cref="Document.Add(IRenderer)"/>.
    /// </exception>
    public static TextRun HeadingReference(string anchor, TextStyle style, bool includeTitle = false)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(style);
        VellumPdf.Document.DestinationName.Validate(anchor, nameof(anchor));
        return new TextRun(string.Empty, style)
        {
            ReferenceAnchor = anchor,
            ReferencesHeading = true,
            IncludesTitle = includeTitle,
        };
    }

    /// <summary>
    /// A run that prints the automatic number of the caption of the table, list or image holding
    /// <paramref name="anchor"/>, and links to that element.
    /// </summary>
    /// <remarks>
    /// The label is a word, <see cref="CaptionCounter.LabelSeparator"/> and the count of the
    /// element's caption, as in <c>Figuur 2.3</c>. The word is the caption's
    /// <see cref="Caption.Label"/>, or the counter's <see cref="CaptionCounter.Label"/> when that is
    /// null. The word and the separator are left out when the word is empty or
    /// <paramref name="includeLabel"/> is <see langword="false"/>. The count is led by the
    /// chapter part and <see cref="CaptionCounter.ChapterSeparator"/> when the counter has a
    /// <see cref="CaptionCounter.ChapterLevel"/>. It does not print <see cref="CaptionCounter.Suffix"/>
    /// or <see cref="CaptionCounter.TextSeparator"/>. It is fixed before any layout and does not change
    /// with the pagination. It links to the anchor as <see cref="PageReference(string, TextStyle)"/>
    /// does, in <paramref name="style"/> with the link added; it is a link under PDF/A and without a
    /// claim.
    /// <para><b>The word is in the language of whoever set it.</b> The counter's word is in the
    /// document's language, whatever the caption's <c>Language</c> is. A caption's own
    /// <c>Label</c> is in the caption's <c>Language</c>, or the document's when it has none. In a
    /// tagged document, where the label prints a word and the element that holds it has another
    /// language, the label declares the word's: on a <c>Span</c> sequence, or under PDF/UA-1 on a
    /// <c>Link</c> that holds nothing else (ISO 14289-1, 7.2). A label of numbers alone declares
    /// nothing. Neither does a label whose word's language is not set or is not a language tag by
    /// RFC 5646: for the counter's word that language is <see cref="Document.Language"/>.</para>
    /// <para><b>For a reference the save's walk reads, these are refused when the document is saved,
    /// before any layout, with <see cref="InvalidOperationException"/> naming the element that holds
    /// the run, except as the next paragraph says:</b> an anchor that starts with
    /// <c>_vellum-</c>, in every document, as for <see cref="PageReference(string, TextStyle)"/>; a
    /// document with no <see cref="Document.CaptionNumbering"/>; a run in the runs of any
    /// <see cref="Heading"/>; a <paramref name="style"/> that sets <see cref="TextStyle.LinkUri"/> or
    /// <see cref="TextStyle.LinkAnchor"/>; an anchor held by anything but the <c>Anchor</c> of a
    /// <see cref="Table.TableElement"/>, a <see cref="ListElement"/> or a <see cref="LayoutImage"/>
    /// (a heading, a paragraph, a run, or a paragraph in an <see cref="AnchoredBlock"/> is refused,
    /// and an image in the same block is not); an element of a kind whose counter in
    /// <see cref="CaptionNumbering"/> is <see langword="null"/>; an element with no
    /// <see cref="Caption"/>; a caption whose <see cref="Caption.Numbered"/> is false; a placement that
    /// draws no caption and so takes no number (a table with its caption before it that a
    /// <see cref="Rendering.Table.TableRenderer"/> starts after its first row, a list that a
    /// <see cref="Rendering.ListRenderer"/> starts after its first item); and an anchor no
    /// element holds. When one reference meets two of these, the first is raised, in the order the table
    /// on <see cref="HeadingNumbering"/> gives.</para>
    /// <para>An element whose numbered caption two elements share is refused with
    /// <see cref="CaptionNumbering"/>'s own refusal, before the reference is read. An anchor on a <see cref="LayoutImage"/> in an
    /// <see cref="AnchoredBlock"/> with <see cref="AnchoredBlock.IsArtifact"/> is refused by the block itself, with or without a
    /// reference, naming the block ("The anchored block at element 0 is an artifact and holds an anchor
    /// on an image"), not the element that holds the run.</para>
    /// <para>The table on <see cref="HeadingNumbering"/> covers a reference in content the document
    /// lays out and draws with its own renderers, and also gives the exception and the point of the save
    /// for a character of the label that no font of the style's
    /// <see cref="TextStyle.FallbackFonts"/> chain covers. For a reference in a renderer of yours, or in
    /// content a renderer skips or does not draw, do not rely on whether the save refuses it, at which
    /// stage, or with which exception; see <see cref="Document.Add(IRenderer)"/>.</para>
    /// <para>The run is refused in a running band, as a page reference is, by the constructor of
    /// <see cref="BandZone"/>, as <see cref="ArgumentException"/> when the zone is built.</para>
    /// <para>Under PDF/UA-1 the reference is a <c>Reference</c> element that holds its <c>Link</c>
    /// (ISO 14289-1, 7.9), one element also where a page end splits the label; a header row that
    /// repeats holds one on each page. A link of yours to the same anchor directly before or after
    /// it, or with only white space between, is in the same <c>Link</c> and <c>Reference</c>. A
    /// label that lies wholly outside its table cell gets neither element.</para>
    /// </remarks>
    /// <param name="anchor">The <c>Anchor</c> of the table, list or image.</param>
    /// <param name="style">The style of the label.</param>
    /// <param name="includeLabel">Whether the word and the counter's label separator come before the
    /// count.</param>
    /// <exception cref="ArgumentNullException"><paramref name="anchor"/> or
    /// <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="anchor"/> is empty, longer than 127
    /// characters, or holds a character outside <c>A-Z a-z 0-9 . _ - :</c>. It is also raised from
    /// <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from this
    /// method, when <paramref name="style"/> names an embedded font another document made, under a
    /// resource name this document does not define.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this method, before any layout, for the refusals the remarks list except the band
    /// zone's. After the layout, when <see cref="Document.StrictDiagnostics"/> turns a diagnostic of
    /// the label into a refusal.
    /// </exception>
    public static TextRun CaptionReference(string anchor, TextStyle style, bool includeLabel = true)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(style);
        VellumPdf.Document.DestinationName.Validate(anchor, nameof(anchor));
        return new TextRun(string.Empty, style)
        {
            ReferenceAnchor = anchor,
            ReferencesCaption = true,
            IncludesLabel = includeLabel,
        };
    }

    /// <summary>True for a run made by <see cref="HeadingReference"/>, whose label is fixed.</summary>
    internal bool ReferencesHeading { get; private init; }

    /// <summary>True for a run made by <see cref="CaptionReference"/>, whose label is fixed.</summary>
    internal bool ReferencesCaption { get; private init; }

    /// <summary>
    /// True for a reference whose label the elements decide before any layout, so no pagination
    /// changes it: a heading reference or a caption reference. The one test that tells these from a
    /// page reference.
    /// </summary>
    internal bool HasFixedLabel => ReferencesHeading || ReferencesCaption;

    /// <summary>For a heading reference, whether the heading's text follows the number.</summary>
    internal bool IncludesTitle { get; private init; }

    /// <summary>For a caption reference, whether the word and the label separator come first.</summary>
    internal bool IncludesLabel { get; private init; }

    /// <summary>The anchor a page, heading or caption reference names, or null for any other run.</summary>
    internal string? ReferenceAnchor { get; private init; }

    internal bool IsReference => ReferenceAnchor is not null;

    /// <summary>
    /// Whether the run draws text: a run with characters, or a reference, whose label is not known
    /// until the pagination is.
    /// </summary>
    internal bool HoldsText => Text.Length > 0 || ReferenceAnchor is not null;

    private TextStyle? _linkedStyle;

    /// <summary>
    /// The style a reference's label is drawn in: <see cref="Style"/> with the link added. One
    /// instance per reference, so its label never joins a run of another style instance.
    /// </summary>
    internal TextStyle LinkedStyle => _linkedStyle ??= Style.WithLinkAnchor(ReferenceAnchor!, isCitation: true);
}
