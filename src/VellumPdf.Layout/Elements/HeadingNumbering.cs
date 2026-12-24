// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Elements;

/// <summary>
/// How a document numbers its headings automatically. Set it on
/// <see cref="Document.HeadingNumbering"/>; a document with none numbers nothing. A further instance
/// on <see cref="Heading.Numbering"/> numbers some level-0 headings in a run of their own, such as
/// appendices.
/// </summary>
/// <remarks>
/// A heading at level <c>L</c> gets a number of <c>L + 1</c> parts, one per level from 0 to
/// <c>L</c>, joined by <see cref="Separator"/>: the second level-1 heading under the third level-0
/// heading is <c>3.2</c>. A part counts the headings of its level since the last heading of a
/// shallower level and starts again at <see cref="Start"/> after one. The number is drawn in front
/// of the heading's text, in the heading's own structure element, and is part of its outline title
/// unless <see cref="Heading.BookmarkTitle"/> is set. <c>{chapter}</c> in a running band keeps the
/// title without the number. A line of a <see cref="TableOfContents"/> prints the number before the
/// title; the heading that titles the table is numbered like any other, so set
/// <see cref="Heading.Numbered"/> false on it. At level 0 the <see cref="Prefix"/> stands before the
/// number in the heading, the line and the outline title.
/// <para><b>One instance is one run.</b> The level-0 headings that set
/// <see cref="Heading.Numbering"/> to the same instance count together, apart from those of the
/// document's run, which set none or set <see cref="Document.HeadingNumbering"/> itself. Deeper
/// headings follow the last numbered level-0 heading, and before the first one the document's run.
/// Each run keeps its level-0 count, in any order of the runs, and takes every setting from its own
/// instance. With <c>Formats = [UpperAlpha, Decimal]</c> and <c>Prefix = "Appendix "</c> the headings
/// read <c>Appendix A</c>, <c>A.1</c>, <c>Appendix B</c>. <b>Do not</b> use <see cref="Start"/> to go
/// on from another run when this one has subsections: it is the first value of every level.</para>
/// <para><b>These are refused when the document is saved, before any layout:</b> a numbered heading
/// that sets
/// <see cref="Heading.Numbering"/> in a document with no <see cref="Document.HeadingNumbering"/> or at
/// a level of 1 to 5; a numbered heading whose <see cref="Heading.Level"/>
/// is negative or 6 or more, because its number would have a part per level while the structure
/// type stops at <c>H6</c>; a value above 3999 in a Roman level; a numbered heading whose first
/// run has a style the number cannot be drawn in, which is a font size or a colour channel that
/// is not finite, a <see cref="VellumPdf.Fonts.Standard14"/> value the enumeration does not name,
/// or an embedded font another document made; a character of the number's text that the
/// fallback chain of the number's style refuses, as set out below; and, under
/// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>, any heading (numbered or not) whose
/// tag skips a level below the previous heading's, or a first heading whose tag is not <c>H1</c>,
/// as ISO 14289-1, 7.4.2 requires. The tag is the one <see cref="Heading.Level"/> gives: levels 0
/// to 4 are <c>H1</c> to <c>H5</c>, and every other level, negative ones included, is <c>H6</c>.
/// All throw <see cref="InvalidOperationException"/> naming the
/// heading. The document is still usable after such a refusal:
/// <see cref="Document.HeadingNumbering"/> and the claim can be changed on it. A heading's own
/// members are init-only, so <see cref="Heading.Numbering"/> on a numbered heading at level 1 to 5
/// means building the document again. So does a Roman value above 3999 in a run that a heading sets
/// with that property; for the document's own run, another <see cref="Document.HeadingNumbering"/>
/// can be set. With <see cref="Document.HeadingNumbering"/> null no number is
/// composed, so a level below 0 or above 5 is then not refused for a number; a numbered heading that
/// sets <see cref="Heading.Numbering"/> is refused for that. A skipped level outside PDF/UA-1 is not refused: the missing level is the digit 0, so a
/// level-2 heading right after a level-0 heading is <c>1.0.1</c>, whatever the format of level 1.
/// </para>
/// <para>The number is drawn in the style of the heading's first run, without that run's link,
/// whether or not the run draws text. <b>A numbered heading's style is checked before any
/// layout</b>, for what the list above names. A document without numbering behaves as it did
/// before this class existed, unless a numbered heading sets <see cref="Heading.Numbering"/>, so with numbering on a numbered heading whose first run is empty
/// can be refused for a style that the same document without numbering saves. An empty first run
/// in a Standard 14 font under a conformance claim puts the number in that font, and the save
/// reports the unembedded-font diagnostic it reports for any run in that font.</para>
/// <para><b>Once the style is accepted, the number's text is refused or reported as a direct run
/// of the same text in that style would be, and at the same point of the save.</b> The text is
/// the formatted parts with <see cref="Separator"/>, <see cref="Suffix"/>,
/// <see cref="TitleSeparator"/> and, at level 0, <see cref="Prefix"/>. The same holds for the label of a
/// <see cref="TextRun.HeadingReference(string, Core.TextStyle, bool)"/>, which holds the number
/// and, with the title, <see cref="TitleSeparator"/> and the heading's text, drawn in the
/// reference's own style, and for the label of a
/// <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/>, which holds the count of a
/// caption and, unless it leaves the label out, the word before it, the counter's or the caption's own.
/// A <see cref="TableOfContents"/> line draws the number's text too, in the
/// table's entry style, which is checked as a paragraph's style is. The table sets out what each
/// source meets. A character the style cannot
/// draw, where no row refuses it, is drawn as a run draws it.</para>
/// <list type="table">
/// <listheader><term>Source and defect</term><description>Exception, and when the save raises
/// it</description></listheader>
/// <item><term>Separator, Suffix or TitleSeparator is null</term><description>
/// <see cref="ArgumentNullException"/> from the <c>init</c> accessor.</description></item>
/// <item><term>Separator, Suffix or TitleSeparator holds an unpaired surrogate or a control
/// character</term><description>
/// <see cref="ArgumentException"/> from the <c>init</c> accessor. The accessor takes no document,
/// so no claim or font reaches it.</description></item>
/// <item><term>Prefix is null</term><description><see cref="ArgumentNullException"/> from the
/// <c>init</c> accessor.</description></item>
/// <item><term>Prefix is white space only, or holds an unpaired surrogate or a control
/// character</term><description><see cref="ArgumentException"/> from the <c>init</c>
/// accessor.</description></item>
/// <item><term>A numbered heading sets <see cref="Heading.Numbering"/> and the document has no
/// <see cref="Document.HeadingNumbering"/>, or its level is 1 to 5</term><description>
/// <see cref="InvalidOperationException"/> before any layout, naming the heading.</description></item>
/// <item><term>A character of the number's text, or of a reference's label, that no font of the
/// style's fallback chain covers</term><description><see cref="InvalidOperationException"/> before
/// any layout, naming the heading and its number or the label. It needs a style whose primary
/// font is embedded, a chain that lacks the character, and a PDF/A claim for a label or a PDF/A or
/// PDF/UA-1 claim for a number. A table of contents line is refused the same way for the number's
/// text in its entry style, naming the table. A chain that covers it saves. For a label in a list item the
/// document does not draw, do not rely on this row; see <see cref="Core.TextStyle.FallbackFonts"/>.
/// </description></item>
/// <item><term>A fallback chain on a Standard 14 primary font, in the style of the number or of a
/// reference</term><description><see cref="InvalidOperationException"/> before any layout under a
/// PDF/A or PDF/UA-1 claim, as for any run; saves without a claim. An item past the depth the read
/// reaches is not read.</description></item>
/// <item><term>A character the font lacks, with no refusal above</term><description>Saves with the
/// diagnostic a direct run gets, and <see cref="Document.StrictDiagnostics"/> makes that an
/// <see cref="InvalidOperationException"/> after the layout, so the document cannot be saved
/// again.</description></item>
/// <item><term>The number's style, that of the first run: a font size or colour channel that is
/// not finite, an undefined <see cref="VellumPdf.Fonts.Standard14"/> value, or an embedded font
/// another document made under a resource name this document does not define</term><description>
/// <see cref="InvalidOperationException"/> before any layout, whatever the first run holds and
/// whatever the claim; a Standard 14 style with a fallback chain, under a claim, meets the chain
/// row first. A first run that is empty, white space or linked is no defect of its own: with a
/// style free of these defects it saves.</description>
/// </item>
/// <item><term>The title a reference prints holds an unpaired surrogate</term><description>
/// <see cref="ArgumentException"/> from the save, after the layout, when the reference's style
/// measures it in an embedded font, as a direct run of that text does; the document cannot be
/// saved again. A Standard 14 style saves with a diagnostic. The method that makes the reference
/// cannot refuse it, because which heading the anchor names is not known until the save.
/// </description></item>
/// <item><term>The reference's own style names an embedded font another document made, under a
/// resource name this document does not define</term><description><see cref="ArgumentException"/>
/// from the save, after the layout, in a paragraph, a table cell and a list item of level 1 or 2.
/// For a list item of level 3 or deeper, do not rely on it. The number's style is
/// refused earlier, as above.
/// A foreign handle in the style's <see cref="Core.TextStyle.FallbackFonts"/> is an
/// <see cref="ArgumentException"/> before any layout where the walk reads the reference, and a
/// handle that this document also defines under that resource name is not detected.
/// </description></item>
/// <item><term>The reference's anchor, in content the table covers</term><description>
/// <see cref="InvalidOperationException"/> before any layout, for the first of these in this
/// order: a name that starts with <c>_vellum-</c>, a document with no
/// <see cref="Document.HeadingNumbering"/>, a reference inside a heading, a style that sets a
/// link, a fallback chain on a Standard 14 primary under a claim, an anchor held by an element
/// that is not a heading or by a run, a heading with <see cref="Heading.Numbered"/> false, and a
/// name no element holds. In a list item of level 3 or deeper that the document draws, the last three come before the
/// fallback-chain one. A label's fallback-chain refusal for an uncovered character comes after
/// the anchor ones.
/// </description></item>
/// <item><term>A <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/>'s anchor, in
/// content the table covers</term><description><see cref="InvalidOperationException"/> before any
/// layout, for the first of these in this order: a name
/// that starts with <c>_vellum-</c>, a document with no <see cref="Document.CaptionNumbering"/>, a
/// reference inside a heading, a style that sets a link, a fallback chain on a Standard 14 primary
/// under a claim, an anchor held by anything that is not the <c>Anchor</c> of a table, a list or an
/// image placement (a heading, a paragraph, a run, or a paragraph in an
/// <see cref="AnchoredBlock"/>; an image in the same block is accepted), a kind whose counter in
/// <see cref="Document.CaptionNumbering"/> is null, an element with no
/// <see cref="Caption"/>, a caption with <see cref="Caption.Numbered"/> false, a placement that
/// draws no caption (see <see cref="CaptionNumbering"/>), and a name no element holds. In a list item
/// of level 3 or deeper that the document draws, the anchor ones come before the fallback-chain one. A
/// label's fallback-chain refusal for an uncovered character comes after the anchor ones.
/// </description></item>
/// </list>
/// <para>A refusal marked "before any layout" is raised from the save, so the document can be saved
/// again once the cause is fixed; one marked "after the layout" is not.
/// <see cref="TextRun.HeadingReference(string, Core.TextStyle, bool)"/> and
/// <see cref="TextRun.CaptionReference(string, Core.TextStyle, bool)"/> repeat the rows that
/// concern a reference.</para>
/// <para>The table covers a reference in content the document lays out and draws with its own
/// renderers: a paragraph, a table cell, a list item, a note block, an <see cref="AnchoredBlock"/>,
/// and a <see cref="Rendering.ParagraphRenderer"/>, <see cref="Rendering.Table.TableRenderer"/> or
/// <see cref="Rendering.ListRenderer"/> added with <see cref="Document.Add(Core.IRenderer)"/>,
/// which the save reads as the element it renders. A table cell reads the white space of a title
/// as <see cref="Elements.Table.Cell.Content"/> does. For a reference anywhere else, in a renderer
/// of yours (any other <see cref="Core.IRenderer"/>, including one that wraps those) or in content
/// a renderer skips or does not draw, do not rely on whether the save refuses it, at which stage,
/// or with which exception. An <see cref="AnchoredBlock"/> with
/// <see cref="AnchoredBlock.IsArtifact"/> refuses a heading reference or a caption reference, as its own
/// remarks say.</para>
/// <para><b>A heading with <see cref="Heading.Numbered"/> false takes no part in the numbering,
/// at any level.</b> The level and style refusals above read numbered headings only, because
/// they exist for the number: none can be composed for a level below 0 or above 5, and that
/// heading gets none. The PDF/UA-1 level check reads every heading. A heading at level -1, 6 or 7
/// with <see cref="Heading.Numbered"/> false saves, tagged as it is without numbering.</para>
/// <para><see cref="Heading.Numbering"/> on a heading with <see cref="Heading.Numbered"/> false is
/// ignored, and so is one on a heading that a renderer of yours holds.</para>
/// <para>Numbers are worked out afresh on every save and are never stored in a
/// <see cref="Heading"/> or its runs. One heading instance added twice gets a number for each
/// placement. A heading with <see cref="Heading.Numbered"/> false has no number and does not
/// advance any counter. A heading inside an element a caller's own renderer holds is not
/// seen.</para>
/// <para>The letters of <see cref="NumberingFormat.UpperAlpha"/> differ from the repeated
/// letters of a page label from 28 on; see that member.</para>
/// </remarks>
public sealed class HeadingNumbering
{
    private NumberingFormat[] _formats = [NumberingFormat.Decimal];
    private int _start = 1;
    private string _separator = ".";
    private string _titleSeparator = " ";
    private string _suffix = "";
    private string _prefix = "";

    /// <summary>The format of each level, level 0 first. The default is decimal for every
    /// level.</summary>
    /// <remarks>
    /// <b>A null list, an empty list and a value <see cref="NumberingFormat"/> does not name
    /// are refused</b> by this <c>init</c> accessor, with <see cref="ArgumentNullException"/>,
    /// <see cref="ArgumentException"/> and <see cref="ArgumentOutOfRangeException"/>. The list is
    /// copied. A level past the end of the list uses the last entry, so one entry formats every
    /// level.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The list is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The list is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An entry is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, when a Roman format gives a part above 3999.
    /// </exception>
    public IReadOnlyList<NumberingFormat> Formats
    {
        get => Array.AsReadOnly(_formats);
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count == 0)
                throw new ArgumentException("A numbering needs the format of at least one level.", nameof(value));
            var copy = new NumberingFormat[value.Count];
            for (var i = 0; i < copy.Length; i++)
            {
                if (!Enum.IsDefined(value[i]))
                    throw new ArgumentOutOfRangeException(
                        nameof(value), value[i], $"The format at index {i} is not a NumberingFormat.");
                copy[i] = value[i];
            }

            _formats = copy;
        }
    }

    /// <summary>The value the first heading of a level gets, and a level restarts at. Default
    /// 1.</summary>
    /// <remarks>
    /// <b>A value below 1 is refused</b> by this <c>init</c> accessor with
    /// <see cref="ArgumentOutOfRangeException"/>, because a part of 0 stands for a level no
    /// heading has reached, and a skipped level is written as <c>0</c>. It applies to every
    /// level.
    /// <para>A Roman level whose part would pass 3999 is refused by the save with
    /// <see cref="InvalidOperationException"/>, so a large value can be accepted here and refused
    /// there.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, when a Roman part would pass 3999.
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

    /// <summary>The text between the parts of a number. Default <c>.</c>.</summary>
    /// <remarks>
    /// <b>A null string, or one with an unpaired surrogate or a control character, is
    /// refused</b> by this <c>init</c> accessor, with <see cref="ArgumentNullException"/> and
    /// <see cref="ArgumentException"/> respectively: a run holding a surrogate fails the save after
    /// the layout when it is drawn in an embedded font, and a control character has no glyph in
    /// the fonts the library ships, so drawing it references <c>.notdef</c>, which PDF/UA-1 and
    /// PDF/A-2 forbid. An empty string joins the parts without a gap. The text is part of the
    /// number's text, so the class remarks say what else is refused.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, for a character of the text that the table in the class remarks lists:
    /// before any layout for the fallback chain of the number's style, of the entry style of a
    /// table of contents line, or of a reference's style for its label, and after the layout under
    /// <see cref="Document.StrictDiagnostics"/>.
    /// </exception>
    public string Separator
    {
        get => _separator;
        init => _separator = Text(value);
    }

    /// <summary>The text between the whole number and the heading's text. Default one
    /// space.</summary>
    /// <remarks>
    /// <b>Null, or a string with an unpaired surrogate or a control character, is refused</b> by this
    /// <c>init</c> accessor with <see cref="ArgumentNullException"/> or
    /// <see cref="ArgumentException"/>, as for
    /// <see cref="Separator"/>. It is drawn after <see cref="Suffix"/>, and is also what a
    /// cross-reference puts between a number and the title it prints. A heading with no text still
    /// gets it, but white space at the end of a line is not drawn, so the text drawn for an empty
    /// heading is the number, with <see cref="Prefix"/> before it at level 0, the suffix and this text
    /// without trailing white space; the outline
    /// title keeps it. The class remarks say what else is refused.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, for a character of the text that the table in the class remarks lists:
    /// before any layout for the fallback chain of the number's style, of the entry style of a
    /// table of contents line, or of a reference's style for its label, and after the layout under
    /// <see cref="Document.StrictDiagnostics"/>.
    /// </exception>
    public string TitleSeparator
    {
        get => _titleSeparator;
        init => _titleSeparator = Text(value);
    }

    /// <summary>The text drawn after the whole number, such as a full stop. Default
    /// empty.</summary>
    /// <remarks>
    /// <b>Null, or a string with an unpaired surrogate or a control character, is refused</b> by this
    /// <c>init</c> accessor with <see cref="ArgumentNullException"/> or
    /// <see cref="ArgumentException"/>, as for
    /// <see cref="Separator"/>. The suffix is drawn and is part of the outline title, but a
    /// cross-reference does not print it: with <c>"."</c> the heading reads <c>1.2.</c> and a
    /// reference to it <c>1.2</c>. The class remarks say what else is refused.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate or a control character. Raised by this accessor, not by
    /// the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, for a character of the text that the table in the class remarks lists (a
    /// reference's label does not print the suffix): before any layout for the fallback chain of
    /// the number's style or of the entry style of a table of contents line, and after the layout
    /// under <see cref="Document.StrictDiagnostics"/>.
    /// </exception>
    public string Suffix
    {
        get => _suffix;
        init => _suffix = Text(value);
    }

    /// <summary>The text drawn before the number of a level-0 heading, with its space, such as
    /// <c>"Appendix "</c>. Default empty.</summary>
    /// <remarks>
    /// <b>Null, white space alone, and a string with a control character or an unpaired surrogate are
    /// refused</b> by this <c>init</c> accessor, with <see cref="ArgumentNullException"/> for null and
    /// <see cref="ArgumentException"/> for the others. White space alone would move the number and show
    /// nothing, and the fonts of this library have no glyph for a control character. The text is part of
    /// the number's text, so the class remarks say what else is refused.
    /// <para>It is drawn at level 0 only: in the heading, in the line of a
    /// <see cref="TableOfContents"/> and in the outline title, unless
    /// <see cref="Heading.BookmarkTitle"/> is set. A deeper number (<c>A.1</c>), a
    /// <see cref="TextRun.HeadingReference(string, Core.TextStyle, bool)"/>, the chapter part of a
    /// caption number and <c>{chapter}</c> do not hold it. A sentence that refers to the heading supplies
    /// its own word: "see appendix A".</para>
    /// <para>On <see cref="Document.HeadingNumbering"/> the word is in
    /// <see cref="Document.Language"/>. In a tagged document, a heading with another
    /// <see cref="Heading.Language"/> declares the document's language, when that is set and is a
    /// language tag, on a <c>Span</c> round the number. On another instance, set with
    /// <see cref="Heading.Numbering"/>, the word is in the heading's language. A table of contents line
    /// and an outline title declare no language.</para>
    /// <para><b>Do not</b> use one instance with a prefix on headings in two languages: the word is then
    /// read in each heading's language. Use an instance per language; each is then a run with a count of
    /// its own.</para>
    /// <para><b>Do not</b> leave the space out: <c>"Appendix"</c> gives <c>AppendixA</c>. A no-break space
    /// (U+00A0) keeps the word and the number on one line.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value is white space only, or holds a control character or an unpaired surrogate. Raised by
    /// this accessor, not by the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not from
    /// this accessor, for a character of the text that the table in the class remarks lists.
    /// </exception>
    public string Prefix
    {
        get => _prefix;
        init
        {
            if (value is null)
                throw new ArgumentNullException(
                    nameof(Prefix), "HeadingNumbering.Prefix is null. Use an empty string for a number with no text before it.");
            if (value.Length > 0 && string.IsNullOrWhiteSpace(value))
                throw new ArgumentException(
                    "HeadingNumbering.Prefix is white space only, so it would move the number and show nothing. " +
                    "Give the word with its space, such as \"Appendix \", or an empty string.", nameof(Prefix));
            _prefix = LayoutText.RequireDrawable(value, nameof(HeadingNumbering), nameof(Prefix));
        }
    }

    // A run holding a lone surrogate in an embedded font fails the save with ArgumentException
    // after the layout. Refused here, as BandZone refuses it, so the save never reaches it. A
    // control character has no glyph in the shipped fonts; it is refused after the surrogate
    // check, so a string holding both keeps the surrogate message.
    internal static string Text(string? value)
    {
        ArgumentNullException.ThrowIfNull(value, "value");
        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length
                && char.IsLowSurrogate(value[i + 1]))
                i++;
            else if (char.IsSurrogate(value[i]))
                throw new ArgumentException(
                    $"The text holds an unpaired surrogate, U+{(int)value[i]:X4} at index {i}.",
                    "value");
        }

        return LayoutText.RefuseControlCharacters(value, "value");
    }

    internal NumberingFormat FormatOf(int level) => _formats[Math.Min(level, _formats.Length - 1)];
}
