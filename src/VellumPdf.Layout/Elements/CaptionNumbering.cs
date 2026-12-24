// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Elements;

/// <summary>
/// How a document numbers the captions of its images, tables and lists. Set it on
/// <see cref="Document.CaptionNumbering"/>; a document with none numbers nothing.
/// </summary>
/// <remarks>
/// Each kind has its own <see cref="CaptionCounter"/>, and a kind whose counter is
/// <see langword="null"/> is not numbered. A placement is <b>counted</b> when its element has a
/// <see cref="Caption"/>, <see cref="Caption.Numbered"/> is true, the counter of its kind is set,
/// the placement draws its caption, and it is not an image in an <see cref="AnchoredBlock"/> with
/// <see cref="AnchoredBlock.IsArtifact"/>, whose caption is drawn as an artifact. Only a counted
/// placement takes a number, and a placement that is not counted advances no count. The numbers
/// run in the order the elements were added, not the order of the pages: an
/// <see cref="AnchoredBlock"/> drawn above an earlier figure keeps its place in that order. A
/// <see cref="Table.TableElement"/> or <see cref="ListElement"/> that splits over pages is one
/// placement. A table whose caption is placed before it and that a
/// <see cref="Rendering.Table.TableRenderer"/> starts at a row after the first, and a list that a
/// <see cref="Rendering.ListRenderer"/> starts at an item after the first, draw no caption and so
/// are not counted.
/// <para>The number is drawn as the first run of the caption's own paragraph, in the style of the
/// caption's first run without its link, so the caption stays one <c>P</c> inside one
/// <c>Caption</c> structure element and, with <c>Label = "Figure"</c> and <c>Suffix = ":"</c>, the
/// text a reader extracts for the third figure is <c>Figure 3: text</c>. <see cref="Caption.Text"/>
/// stays the caller's text, without the number.</para>
/// <para><b>These are refused when the document is saved, before any layout, so the document can
/// be saved again once the cause is fixed:</b> a chapter level with no heading numbering on the
/// document; a counted caption reached from two different
/// elements, or from two placements that both draw it, because it would carry one number in two
/// places; a Roman count above 3999; and a counted caption whose first run has no style or a style
/// the number cannot be drawn in. All throw <see cref="InvalidOperationException"/>. The
/// chapter-level refusal names the kind of the counter and its level; the others name the element.
/// The one exception is the <see cref="Document.StrictDiagnostics"/> row of the table, raised
/// after the layout, which leaves the document unsaveable. Renderers of one element are one
/// placement when at most one of them draws the caption: a table with its caption before the rows
/// drawn in two pieces is not refused, and with the caption after them it is, because each piece
/// draws it. The table says which call raises each refusal.</para>
/// <list type="table">
/// <listheader><term>Source and defect</term><description>Exception, and when it is
/// raised</description></listheader>
/// <item><term>A <see cref="CaptionCounter"/> string that is null, or holds an unpaired surrogate or
/// a control character</term><description><see cref="ArgumentNullException"/> or
/// <see cref="ArgumentException"/> from the <c>init</c> accessor.</description></item>
/// <item><term>A <see cref="Caption.Label"/> that is white space only, or holds an unpaired
/// surrogate or a control character</term><description><see cref="ArgumentException"/> from the
/// <c>init</c> accessor.</description></item>
/// <item><term>A <see cref="CaptionCounter.Format"/> the enumeration does not name, or a
/// <see cref="CaptionCounter.Start"/> below 1</term><description>
/// <see cref="ArgumentOutOfRangeException"/> from the <c>init</c> accessor.</description></item>
/// <item><term>A <see cref="CaptionCounter.ChapterLevel"/> below 0 or above 5</term><description>
/// <see cref="ArgumentOutOfRangeException"/> from the <c>init</c> accessor.</description></item>
/// <item><term>A <see cref="CaptionCounter.ChapterLevel"/> on any counter, and no
/// <see cref="Document.HeadingNumbering"/></term><description><see cref="InvalidOperationException"/>
/// from the save, before any layout, whether or not a caption is counted.</description></item>
/// <item><term>A Roman <see cref="CaptionCounter.Format"/> and a count above 3999</term>
/// <description><see cref="InvalidOperationException"/> from the save, before any
/// layout.</description></item>
/// <item><term>A counted caption whose first run has a null style</term><description>
/// <see cref="InvalidOperationException"/> from the save, before any layout. The number is drawn
/// in that style and there is none. A caption that is not counted saves as it does without
/// numbering.</description></item>
/// <item><term>The style of a counted caption's first run: a font size or colour channel that is
/// not finite, an undefined <see cref="VellumPdf.Fonts.Standard14"/> value, or an embedded font
/// another document made under a resource name this document does not define</term><description>
/// <see cref="InvalidOperationException"/> from the save, before any layout. A caption that is
/// not counted is checked as it is without numbering, after the layout has
/// started.</description></item>
/// <item><term>A character of the number's text that the fallback chain of the number's style
/// refuses, or a fallback chain on a Standard 14 primary font under a claim</term><description>
/// <see cref="InvalidOperationException"/> before any layout, as a direct run of the same text in
/// that style is refused; the rows of <see cref="HeadingNumbering"/> say when. A character the
/// font lacks, with no refusal there, saves with the diagnostic a direct run gets, which
/// <see cref="Document.StrictDiagnostics"/> makes an <see cref="InvalidOperationException"/> after
/// the layout; that save cannot be repeated.</description></item>
/// <item><term>One counted <see cref="Caption"/> given to two elements of any kind, or drawn by
/// two placements</term><description><see cref="InvalidOperationException"/> from the save,
/// before any layout, naming two sites. Give each element its own caption, or set
/// <see cref="Caption.Numbered"/> to false.</description></item>
/// </list>
/// <para>The refusals of a <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> to a
/// caption are on that method and in the table on <see cref="HeadingNumbering"/>.</para>
/// <para><b>Do not rely</b> on a number in a renderer of yours that wraps one of the library's:
/// the save does not see the wrapped element, and when its caption is counted elsewhere the
/// wrapper draws that number too. Do not give one numbered <see cref="Caption"/> to two
/// placements, and do not read <see cref="Caption.Text"/> for the number. The counter's word takes the
/// document's language, also in a caption whose <see cref="Caption.Language"/> is another one, and a
/// caption's own <see cref="Caption.Label"/> takes the caption's.</para>
/// </remarks>
public sealed class CaptionNumbering
{
    /// <summary>The counter of the captions of <see cref="Elements.LayoutImage"/>;
    /// <see langword="null"/>, the default, numbers none.</summary>
    /// <remarks>Nothing is refused here. The rules are on <see cref="CaptionNumbering"/>.</remarks>
    public CaptionCounter? Figures { get; init; }

    /// <summary>The counter of the captions of <see cref="Table.TableElement"/>;
    /// <see langword="null"/>, the default, numbers none.</summary>
    /// <remarks>Nothing is refused here. The rules are on <see cref="CaptionNumbering"/>.</remarks>
    public CaptionCounter? Tables { get; init; }

    /// <summary>The counter of the captions of <see cref="ListElement"/>;
    /// <see langword="null"/>, the default, numbers none.</summary>
    /// <remarks>Nothing is refused here. The rules are on <see cref="CaptionNumbering"/>.</remarks>
    public CaptionCounter? Lists { get; init; }
}

/// <summary>
/// The settings that write one kind of caption number: its label, format, first value and the
/// text around it. It holds no count.
/// </summary>
/// <remarks>
/// A number is drawn as <c>Label LabelSeparator Count Suffix TextSeparator</c> before the caption's
/// own text: with <see cref="Label"/> <c>"Figuur"</c> and <see cref="Suffix"/> <c>":"</c>, the
/// third counted figure reads <c>Figuur 3: text</c>. The label and its separator are left out when
/// <see cref="Label"/> is empty, and the library supplies no label text of its own. A caption's
/// own <see cref="Caption.Label"/> takes the place of <see cref="Label"/> for that caption. With
/// <see cref="ChapterLevel"/> set the count follows the number of the chapter it is in, as
/// <c>Label LabelSeparator Chapter ChapterSeparator Count Suffix TextSeparator</c>, and reads
/// <c>Figuur 2.3: text</c> for the third figure of chapter 2.
/// A <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> prints the same number without
/// the <see cref="Suffix"/> and the <see cref="TextSeparator"/>, and without the label and its separator
/// when it is made with <c>includeLabel</c> false: <c>Figuur 2.3</c>.
/// <para><b>One instance can serve two kinds.</b> With <c>Figures = c, Tables = c</c> both kinds
/// share every setting of <c>c</c>, and each keeps its own count.</para>
/// <para><b>A null string is refused</b> by each <c>init</c> accessor here with
/// <see cref="ArgumentNullException"/>, and <b>a string with an unpaired surrogate or a control
/// character</b> with <see cref="ArgumentException"/>: a run holding a surrogate fails the save
/// after the layout when it is drawn in an embedded font, and a control character has no glyph in
/// the fonts the library ships, so drawing it references <c>.notdef</c>, which PDF/UA-1 and PDF/A-2
/// forbid. <b>A <see cref="Format"/> the enumeration does not name, a <see cref="Start"/> below 1
/// and a <see cref="ChapterLevel"/> outside 0 to 5 are refused</b> with
/// <see cref="ArgumentOutOfRangeException"/>. A Roman count above 3999, a chapter level on a
/// document with no <see cref="Document.HeadingNumbering"/>, and the number's text are refused
/// by the save, not here; see <see cref="CaptionNumbering"/>.</para>
/// </remarks>
public sealed class CaptionCounter
{
    private string _label = "";
    private string _labelSeparator = " ";
    private NumberingFormat _format;
    private int _start = 1;
    private string _suffix = "";
    private string _textSeparator = " ";
    private int? _chapterLevel;
    private string _chapterSeparator = ".";

    // The same rule as HeadingNumbering's strings: null, an unpaired surrogate, a control character.
    internal static string Text(string? value) => HeadingNumbering.Text(value);

    /// <summary>The word before the number, such as <c>Figuur</c>. Default empty: no label. A
    /// caption that sets <see cref="Caption.Label"/> has its own instead.</summary>
    /// <remarks>
    /// <b>A null string, or one with an unpaired surrogate or a control character, is
    /// refused</b> by this <c>init</c> accessor, as the type remarks say.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, before any layout, when a character of the number's
    /// text is one the fallback chain of the caption's style refuses; see
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public string Label
    {
        get => _label;
        init => _label = Text(value);
    }

    /// <summary>The text between the label and the number. Default one space. Not written when the
    /// word is empty: <see cref="Label"/>, or the caption's own <see cref="Caption.Label"/> where it
    /// is set.</summary>
    /// <remarks>
    /// <b>A null string, or one with an unpaired surrogate or a control character, is
    /// refused</b> by this <c>init</c> accessor, as the type remarks say.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, before any layout, when a character of the number's
    /// text is one the fallback chain of the caption's style refuses; see
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public string LabelSeparator
    {
        get => _labelSeparator;
        init => _labelSeparator = Text(value);
    }

    /// <summary>How the count is written. Default <see cref="NumberingFormat.Decimal"/>.</summary>
    /// <remarks>
    /// <b>A value <see cref="NumberingFormat"/> does not name is refused</b> by this <c>init</c>
    /// accessor with <see cref="ArgumentOutOfRangeException"/>. A Roman format above 3999 is
    /// refused by the save; see <see cref="CaptionNumbering"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a defined member.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, when the format is Roman and a count passes 3999.
    /// </exception>
    public NumberingFormat Format
    {
        get => _format;
        init => _format = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(Format), value, "The caption number format is not a member of NumberingFormat.");
    }

    /// <summary>The value of the first counted caption. Default 1.</summary>
    /// <remarks>
    /// <b>A value below 1 is refused</b> by this <c>init</c> accessor with
    /// <see cref="ArgumentOutOfRangeException"/>, as <see cref="HeadingNumbering.Start"/> refuses
    /// it. A Roman format whose count would pass 3999 is refused by the save, so a large value can
    /// be accepted here and refused there.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, when <see cref="Format"/> is Roman and a count
    /// passes 3999, which a large value makes happen sooner.
    /// </exception>
    public int Start
    {
        get => _start;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _start = value;
        }
    }

    /// <summary>The text drawn after the number, such as a colon. Default empty. A
    /// <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> does not print it.</summary>
    /// <remarks>
    /// <b>A null string, or one with an unpaired surrogate or a control character, is
    /// refused</b> by this <c>init</c> accessor, as the type remarks say.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, before any layout, when a character of the number's
    /// text is one the fallback chain of the caption's style refuses; see
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public string Suffix
    {
        get => _suffix;
        init => _suffix = Text(value);
    }

    /// <summary>The text between the number with its suffix and the caption's own text. Default one
    /// space. A <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> does not print
    /// it.</summary>
    /// <remarks>
    /// <b>A null string, or one with an unpaired surrogate or a control character, is
    /// refused</b> by this <c>init</c> accessor, as the type remarks say.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, before any layout, when a character of the number's
    /// text is one the fallback chain of the caption's style refuses; see
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public string TextSeparator
    {
        get => _textSeparator;
        init => _textSeparator = Text(value);
    }

    /// <summary>The deepest heading level whose number prefixes the count and restarts it, 0 to 5.
    /// Default <see langword="null"/>: one count for the whole document, with no chapter part.</summary>
    /// <remarks>
    /// <b>A level below 0 or above 5 is refused</b> by this <c>init</c> accessor with
    /// <see cref="ArgumentOutOfRangeException"/>, because a heading number has a part for each of the six
    /// levels. <b>A chapter level needs <see cref="Document.HeadingNumbering"/>:</b> a save of a
    /// document that sets one on any counter and no heading numbering throws
    /// <see cref="InvalidOperationException"/> before any layout, whether or not a caption is counted,
    /// because no heading has a number to prefix.
    /// <para>The chapter part is the heading numbers of levels 0 to the chapter level, joined by
    /// <see cref="HeadingNumbering.Separator"/>. Both are those of the run the caption follows (see
    /// <see cref="Heading.Numbering"/>), so a caption in an appendix reads <c>A.1</c>, without
    /// <see cref="HeadingNumbering.Prefix"/>. A level no numbered heading has reached since its
    /// parent is written <c>0</c>, as a heading number writes it. The count starts again at
    /// <see cref="Start"/> after each numbered heading of a level up to the chapter level. A heading
    /// with <see cref="Heading.Numbered"/> false neither restarts the count nor changes the chapter
    /// part. There is no restart without the chapter part.</para>
    /// <para><b>Do not</b> parse the chapter part as digits. It is written in the format of each
    /// heading level, so with Roman level-0 headings a caption can read <c>II.0.1</c>.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 0 or above 5. Raised by this
    /// accessor, not by the save.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, before any layout, when a value is set and
    /// <see cref="Document.HeadingNumbering"/> is <see langword="null"/>.
    /// </exception>
    public int? ChapterLevel
    {
        get => _chapterLevel;
        init
        {
            if (value is { } level) ArgumentOutOfRangeException.ThrowIfNegative(level);
            if (value is > 5) throw new ArgumentOutOfRangeException(nameof(value), value, "A chapter level is 0 to 5.");
            _chapterLevel = value;
        }
    }

    /// <summary>The text between the chapter part and the count. Default <c>.</c>. Written only when
    /// <see cref="ChapterLevel"/> is set.</summary>
    /// <remarks>
    /// <b>A null string, or one with an unpaired surrogate or a control character, is
    /// refused</b> by this <c>init</c> accessor, as the type remarks say.
    /// <para><b>Do not pass</b> an empty string unless the run-together number is wanted: it is
    /// accepted, and the chapter part and the count then read as one, so chapter 2, count 3 reads
    /// <c>23</c>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised by the save, not by this accessor, before any layout, when a character of the number's
    /// text is one the fallback chain of the caption's style refuses; see
    /// <see cref="CaptionNumbering"/>.
    /// </exception>
    public string ChapterSeparator
    {
        get => _chapterSeparator;
        init => _chapterSeparator = Text(value);
    }
}
