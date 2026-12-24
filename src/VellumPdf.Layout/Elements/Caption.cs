// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;
using VellumPdf.Layout.Rendering;

namespace VellumPdf.Layout.Elements;

/// <summary>Where a <see cref="Caption"/> sits against the element it describes.</summary>
/// <remarks>
/// <b>Do not switch exhaustively over this enumeration.</b> A later release can add members.
/// Each element that takes a caption accepts one placement or two, and refuses the other when the
/// placement is set; see its <c>CaptionPlacement</c> property.
/// </remarks>
public enum CaptionPlacement
{
    /// <summary>The caption is drawn above the element it describes.</summary>
    Before = 0,

    /// <summary>The caption is drawn below the element it describes.</summary>
    After = 1,
}

/// <summary>
/// The caption of a table, a list or an image, set with the <c>Caption</c> property of that
/// element. It holds text runs as a <see cref="Paragraph"/> does.
/// </summary>
/// <remarks>
/// <b>A caption is not an element of its own.</b> It is laid out by the element it belongs to,
/// at the width that element gives it, and it cannot be added to a <see cref="Document"/>.
/// Whether a document holds one is decided where it is set: an element refuses a caption whose
/// text is empty or white space only, and a placement it does not support, from the
/// <c>init</c> accessor that receives it, with <see cref="ArgumentException"/>.
/// <para>In a tagged document a table holds the caption as its first or last structure child
/// (ISO 32000-1, Table 337), a list as its first (Table 336), and an image the document
/// draws in the flow or in a block is written as a <c>Div</c> holding the <c>Figure</c> and then the
/// caption; a band logo ignores its caption (ISO 32000-2, Table 372; ISO/TS 32005, Table 5).
/// That <c>Div</c> is a child of the document, or of the <c>Div</c> of an anchored block that holds
/// more than one element. An artifact block and its caption are drawn untagged. The
/// caption's text is in a <c>P</c> inside a <c>Caption</c> element. An untagged document draws the
/// same text and writes no structure.</para>
/// <para><b>A caption is kept with what it describes.</b> It never stands alone on a page, and
/// a table or list that splits across pages shows it once, with the first part when it is placed
/// before and with the last part when it is placed after.</para>
/// <para><b>What must fit on one page with a caption.</b> In the document's flow, the caption's lines and its gap are
/// reserved on the side the caption sits: before the element, off the top of the page where the
/// element starts, and after it, off the bottom of the page where it ends. The save throws
/// <see cref="InvalidOperationException"/> when the element's renderer, given an empty page less
/// that reserve, would place nothing of the element, or only part of a list's first entry. For a
/// table, the next paragraph says which rows count. Below other content the element moves to the
/// next page instead. What the renderer places first, or last with the caption after, is its own
/// decision. The element's own vertical margins come off the page as well, and a caption whose
/// lines are taller than the content height less those margins is refused the same way. In an
/// <see cref="AnchoredBlock"/> the caption of an image is laid out with its image in the room the
/// block gives; an image and caption that do not fit there are refused, as
/// <see cref="AnchoredBlock.Add(LayoutImage)"/> says.</para>
/// <para><b>Which table rows are held with the caption.</b> A caption before holds the first data
/// row, with the RowSpan group it starts. A caption after holds the last, with the group it ends.
/// The repeated header rows count with either placement, because they are laid out above the held
/// rows on every page. The effect of the caption is a difference from the same table without one:
/// the caption's reserve takes R from a page, where R is the caption's lines plus its gap. With a
/// caption before it takes R from the table's first page. With a caption after it takes R from each
/// page that carries part of the last row, because the last row stops above the caption on every
/// page it is cut over, and the caption itself is drawn on the last of them. The held rows have to
/// fit in the room that is left. Otherwise the table moves to the next page, or, at a page top, the save
/// is refused. Whole or cut is decided as without a caption, against an empty page. A held group
/// that fits an empty page under the header rows is not cut to make room, so the save is refused
/// when it does not fit beside the caption. A held row that is cut is cut in the room left beside
/// the caption, as the same row would be cut without a caption on a page that much shorter, as long
/// as that page holds a line of each of its cells, with that cell's padding, under the header
/// rows. The height of a RowSpan group is the height it is laid out at, and a group that does not fit an empty page has its
/// cells read unbroken, as it does without a caption (#679, see <see cref="Table.TableElement"/>).
/// The caption's reserve takes room from the page it is on, so a row that is not held can move to a
/// later page. Below other content the table moves to the next page and these conditions are tested
/// on that page. A table that a renderer of yours lays out (forwarding the document's context,
/// through <c>WithArea</c>, or under <c>new LayoutContext</c>) reads its cells unbroken (#679, see
/// <see cref="Table.TableElement"/>), and none of this is promised there.</para>
/// <para><b>The message of a fit refusal.</b> For the refusals above, the save throws
/// <see cref="InvalidOperationException"/> from the layout, which has started by then, so the
/// document cannot be saved again. Do not rely
/// on which message a given refusal gives, or whether it names the caption: it depends on the
/// element, the reason and the context the renderer is laid out in, and a later release may change
/// it.</para>
/// <para><b>A caption takes a number</b> when <see cref="Document.CaptionNumbering"/> counts the
/// placement of its element, and <see cref="Numbered"/> is true. In a tagged document the number
/// is drawn in front of the caption's own runs, in the same <c>P</c>. <b>A counted caption is not
/// shared:</b> the save throws <see cref="InvalidOperationException"/> when one counted caption is
/// held by two elements or drawn by two placements, and when the first run of a counted caption
/// has no style. These are raised before any layout, so the document can be saved again.
/// <see cref="CaptionNumbering"/> has the rule and the table of refusals.</para>
/// </remarks>
public sealed class Caption
{
    private readonly List<TextRun> _runs;
    private Paragraph? _body;
    private double _spacing = DefaultSpacing;

    /// <summary>The gap used when <see cref="Spacing"/> is not set: 6 points, half the size of the
    /// default font.</summary>
    internal const double DefaultSpacing = 6;

    /// <summary>Creates a caption from one run of text.</summary>
    /// <remarks>
    /// A null <paramref name="text"/> is refused here. A text that is empty or white space only is
    /// accepted here and refused by the element the caption is set on, from the <c>Caption</c>
    /// setter of that element; see the type remarks. A null <paramref name="style"/> is
    /// <see cref="TextStyle.Default"/>. The caption's runs are refused for what a paragraph's runs
    /// are refused for; see <see cref="TextRun"/> and <see cref="TextStyle"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised where a paragraph's runs raise it; see <see cref="TextRun"/> and
    /// <see cref="TextStyle"/>. For a text that is empty or white space only, the <c>Caption</c>
    /// setter of the table, list or image raises it, not this constructor, as that setter documents.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this constructor, where a paragraph's runs raise it (see
    /// <see cref="TextRun"/> and <see cref="TextStyle"/>), and, in the document's flow, for a caption
    /// whose own lines do not fit the content height of an empty page, as the remarks of this type give. Under a renderer
    /// of yours, see <see cref="Table.TableElement"/> (#679): do not rely on the outcome. With
    /// <see cref="Document.CaptionNumbering"/> set, also for the refusals on
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public Caption(string text, TextStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        _runs = [new TextRun(text, style ?? TextStyle.Default)];
    }

    /// <summary>Creates a caption from a sequence of runs.</summary>
    /// <remarks>
    /// A run may link, carry an anchor or be a page, heading or caption reference, and is read before the layout as a
    /// paragraph's run is. A null sequence, or a null run in it, is refused here. An empty sequence
    /// is accepted here and refused by the element the caption is set on, from the <c>Caption</c>
    /// setter of that element. The caption's runs are refused for what a paragraph's runs are
    /// refused for; see <see cref="TextRun"/> and <see cref="TextStyle"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="runs"/> is <see langword="null"/> or contains <see langword="null"/>. From
    /// the save, raised where a paragraph's runs raise it; see <see cref="TextRun"/>, which says
    /// which runs a null style refuses.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// Raised where a paragraph's runs raise it; see <see cref="TextRun"/> and
    /// <see cref="TextStyle"/>. For an empty sequence, or when no run holds a character that is not
    /// white space and none is a page, heading or caption reference, the <c>Caption</c> setter raises it, not this
    /// constructor, as that setter documents.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this constructor, where a paragraph's runs raise it (see
    /// <see cref="TextRun"/> and <see cref="TextStyle"/>), and, in the document's flow, for a caption
    /// whose own lines do not fit the content height of an empty page, as the remarks of this type give. Under a renderer
    /// of yours, see <see cref="Table.TableElement"/> (#679): do not rely on the outcome. With
    /// <see cref="Document.CaptionNumbering"/> set, also for the refusals on
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public Caption(IEnumerable<TextRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        _runs = [.. runs];
        for (var i = 0; i < _runs.Count; i++)
        {
            if (_runs[i] is null)
                throw new ArgumentNullException(nameof(runs), $"The run at index {i} is null.");
        }
    }

    /// <summary>The runs of the caption, in order.</summary>
    /// <remarks>Possibly empty, which an element refuses; see the type remarks.</remarks>
    public IReadOnlyList<TextRun> Runs => _runs;

    /// <summary>The text of every run, concatenated in order.</summary>
    /// <remarks>The number a counted caption draws is not part of it; see <see cref="CaptionNumbering"/>.</remarks>
    public string Text => string.Concat(_runs.Select(r => r.Text));

    /// <summary>How the caption's lines are aligned in the width it is given.</summary>
    /// <remarks>
    /// The default is <see cref="HorizontalAlignment.Left"/>. <b>A value that is not a member of
    /// the enumeration is refused:</b> this <c>init</c> accessor throws
    /// <see cref="ArgumentOutOfRangeException"/> naming <c>Alignment</c>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor for a value the enumeration does not name.
    /// </exception>
    public HorizontalAlignment Alignment
    {
        get => _alignment;
        init => _alignment = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(Alignment), value, "The caption alignment is not a member of HorizontalAlignment.");
    }

    private HorizontalAlignment _alignment = HorizontalAlignment.Left;

    /// <summary>
    /// The gap, in points, between the caption and the element it describes. The default is 6, half
    /// the size of <see cref="TextStyle.Default"/>, which sets a caption off from a table or a
    /// list without the two reading as separate blocks.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not finite or is below zero is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentOutOfRangeException"/> naming <c>Spacing</c>. Negative zero is
    /// accepted and means 0. The gap is part of the space the caption reserves, so it counts in
    /// whether the caption and the element fit together on a page.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from this <c>init</c> accessor when the value is <c>NaN</c>, infinite or below zero.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, in the document's flow, when the gap takes the room the element and its
    /// caption need on an empty page; see the remarks of <see cref="Caption"/>.
    /// </exception>
    public double Spacing
    {
        get => _spacing;
        init => _spacing = double.IsFinite(value) && value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(Spacing), value, "A caption's Spacing must be finite and not negative.");
    }

    /// <summary>
    /// The language of the caption's text and of its own <see cref="Label"/>, a language tag such
    /// as <c>"nl-NL"</c>, or null, the default, when it is the document's. In a tagged document it is written as <c>/Lang</c> on
    /// the <c>P</c> inside the <c>Caption</c> element (ISO 32000-1, 14.9.2.3). The element the
    /// caption belongs to takes nothing from it: an image's alternate text stays in the
    /// document's language.
    /// </summary>
    /// <remarks>
    /// <b>A value that is not a well-formed language tag is refused.</b> This <c>init</c> accessor
    /// throws <see cref="ArgumentException"/> with <c>ParamName</c> <c>Language</c>, under every
    /// <see cref="Document.Conformance"/> and in untagged documents too. The form is that of BCP 47
    /// (RFC 5646, section 2.1), which <c>ISO 32000-2:2020, 14.9.2.2</c> names. A file with a
    /// PDF/A-2 or PDF/UA-1 claim is PDF 1.7, and <c>ISO 32000-1:2008, 14.9.2.2</c> names the older
    /// RFC 3066, whose grammar also takes <c>en-1</c>. This member holds every document to the
    /// newer form, and each tag it takes is a tag by RFC 3066 too. The value is read after white
    /// space is trimmed from both ends; no registry is read, so <c>xx</c> passes. <c>en_US</c>,
    /// <c>en-</c> and <c>en-1</c> are refused.
    /// <para><b>The older members accept every value.</b> <see cref="Paragraph.Language"/> is one of
    /// them. Under PDF/A-2a and PDF/UA-1 the save reports a value that is not a tag by RFC 3066 as
    /// <see cref="LayoutDiagnosticCode.LanguageNotATag"/>. <c>en-1</c> is a tag by that grammar, so
    /// it is not reported.</para>
    /// <para><b>The counter's word stays in the document's language.</b> <see
    /// cref="CaptionCounter.Label"/> is one word for every caption it counts that sets no word of its
    /// own, so where this language
    /// differs, <see cref="Label"/> is null and the counter has a <c>Label</c>, the number drawn
    /// before the caption's text, "Table 2. " for one, is written in a <c>Span</c> that declares
    /// <see cref="Document.Language"/>. A caption reference prints that word and not the caption's
    /// text, and does not take this language.</para>
    /// <para><b>A word of the caption's own, <see cref="Label"/>, is in this language.</b> No
    /// <c>Span</c> is written round it in the caption. A caption reference prints it too, and where
    /// the element that holds the reference has another language, the label declares this one.</para>
    /// <para><b>What is ignored.</b> Null, an empty string and white space write no <c>/Lang</c>.
    /// Neither does an untagged document, an image in an artifact block or a band logo, which draws
    /// no caption. The value is trimmed where it is written. With the counter's word drawn and no
    /// <see cref="Document.Language"/>, or one that is not a tag by RFC 5646, no <c>Span</c> is
    /// written and the word is read in the caption's language; <b>do not rely on</b> that: set the
    /// document's language.</para>
    /// <para><b>Under a PDF/A-2 claim a tag over 32,767 bytes as written is refused by the
    /// save</b> (ISO 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor for a value that is not a well-formed language tag.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, under a PDF/A-2 claim, for a tag over 32,767
    /// bytes as written in a tagged document.
    /// </exception>
    public string? Language
    {
        get => _language;
        init => _language = LanguageTags.Require(value, nameof(Caption), nameof(Language));
    }

    private string? _language;

    /// <summary>
    /// The word before this caption's number, such as <c>"Tabel"</c>, instead of the
    /// <see cref="CaptionCounter.Label"/> of the counter that counts it. Null, the default, takes the
    /// counter's; an empty string draws the number alone, with no
    /// <see cref="CaptionCounter.LabelSeparator"/>.
    /// </summary>
    /// <remarks>
    /// <b>A value of white space only is refused.</b> This <c>init</c> accessor throws
    /// <see cref="ArgumentException"/> with <c>ParamName</c> <c>Label</c>, because the caption would
    /// show a number with no word before it. <see cref="CaptionCounter.Label"/> accepts white space
    /// that holds no control character, such as a space or U+00A0.
    /// <b>So is a value with a control character or an unpaired surrogate,</b> which cannot be drawn.
    /// <para>The word changes this caption alone. The count, <see cref="CaptionCounter.Format"/>, the
    /// separators and <see cref="CaptionCounter.Suffix"/> stay the counter's, and the word never picks
    /// the count: with "Tabel" on the second table of a document, the tables read "Table 1",
    /// "Tabel 2" and "Table 3". A <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/>
    /// to the element prints the same word, or none when it is made with <c>includeLabel</c>
    /// false.</para>
    /// <para><b>The word is in the caption's <see cref="Language"/>.</b> With no <c>Language</c> it
    /// counts as the document's, so <b>do not set</b> a word of another language without setting
    /// <c>Language</c> too.</para>
    /// <para><b>Do not pass</b> a trailing space: <see cref="CaptionCounter.LabelSeparator"/> is
    /// written after the word.</para>
    /// <para><b>What is ignored.</b> A caption that takes no number draws no word: no
    /// <see cref="Document.CaptionNumbering"/> or no counter for its element, <see cref="Numbered"/>
    /// false, an image in an artifact block, and a placement that draws no caption, such as a band
    /// logo. The value is not part of <see cref="Text"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Raised from this <c>init</c> accessor for a value of white space only, or one that holds a
    /// control character or an unpaired surrogate.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from the save, not from this property, for a character of the number's text that the
    /// fallback chain of the caption's style refuses; see <see cref="CaptionNumbering"/>.
    /// </exception>
    public string? Label
    {
        get => _label;
        init
        {
            if (value is { Length: > 0 } && string.IsNullOrWhiteSpace(value))
                throw new ArgumentException(
                    "Caption.Label is white space only, so the caption would show a number with no word before it. " +
                    "Give the word, such as \"Tabel\", an empty string for the number alone, or null for the counter's Label.",
                    nameof(Label));
            _label = value is null ? null : LayoutText.RequireDrawable(value, nameof(Caption), nameof(Label));
        }
    }

    private string? _label;

    // The paragraph the renderers lay out. Built once, on first use, because Alignment is an init
    // property and so is not known while the constructor runs. A caption whose placement takes a
    // number is laid out through NumberedBody instead (CaptionNumberTable.BodyOf); this one is
    // also the owner the navigation walk registers run anchors under for a caption that takes none.
    internal Paragraph Body => _body ??= new Paragraph(_runs)
    {
        Alignment = _alignment,
    };

    // The paragraph of a counted caption: the number's run in front of the caption's own, in one
    // paragraph and so in one marked-content sequence. The caption's runs are shared, not copied.
    internal Paragraph NumberedBody(TextRun number) =>
        new([number, .. _runs]) { Alignment = _alignment };

    /// <summary>
    /// Whether the caption takes a number when <see cref="Document.CaptionNumbering"/> counts its
    /// element. The default is true.
    /// </summary>
    /// <remarks>
    /// <b>A <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> to the element of a
    /// caption with this false is refused</b> by the save, before any layout, because the caption has
    /// no number to print. Nothing else is refused here: false leaves the caption drawn as it is
    /// without numbering, taking no number and advancing no count.
    /// With no <see cref="Document.CaptionNumbering"/> the value has no effect. The rules that
    /// decide whether a placement is counted, and what is refused when it is, are on
    /// <see cref="CaptionNumbering"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this property, before any layout, when a
    /// <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> names the anchor of the
    /// element that holds this caption while this is <see langword="false"/>.
    /// </exception>
    public bool Numbered { get; init; } = true;

    // Whether the caption's text is empty or white space by char.IsWhiteSpace, with no page,
    // heading or caption reference, whose label the save fills in. A character that is not white space and
    // shows nothing, U+200B for one, is not blank here.
    internal bool IsBlank()
    {
        foreach (var run in _runs)
        {
            if (run.IsReference) return false;
            foreach (var c in run.Text)
                if (!char.IsWhiteSpace(c)) return false;
        }

        return true;
    }

    /// <summary>
    /// The one check every element applies to a caption it receives, raised from its
    /// <c>init</c> accessor. A null caption means none.
    /// </summary>
    internal static Caption? Validate(Caption? caption, string property)
    {
        if (caption is not null && caption.IsBlank())
            throw new ArgumentException(
                "A caption must hold at least one character that is not white space, because it " +
                "would draw nothing and be tagged as an empty Caption element.",
                property);
        return caption;
    }

    /// <summary>
    /// The check every element applies to a placement it receives: a value the enumeration does not
    /// name is refused, and so is the one placement the element does not support.
    /// </summary>
    internal static CaptionPlacement ValidatePlacement(
        CaptionPlacement value, CaptionPlacement refused, bool refuseIt, string property, string reason)
    {
        if (value is not (CaptionPlacement.Before or CaptionPlacement.After))
            throw new ArgumentOutOfRangeException(property, value, "The caption placement is not Before or After.");
        if (refuseIt && value == refused)
            throw new ArgumentException(reason, property);
        return value;
    }
}
