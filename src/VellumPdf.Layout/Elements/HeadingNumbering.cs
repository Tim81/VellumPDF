// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Elements;

/// <summary>
/// How a document numbers its headings automatically. Set it on
/// <see cref="Document.HeadingNumbering"/>; a document with none numbers nothing.
/// </summary>
/// <remarks>
/// A heading at level <c>L</c> gets a number of <c>L + 1</c> parts, one per level from 0 to
/// <c>L</c>, joined by <see cref="Separator"/>: the second level-1 heading under the third level-0
/// heading is <c>3.2</c>. A part counts the headings of its level since the last heading of a
/// shallower level and starts again at <see cref="Start"/> after one. The number is drawn in front
/// of the heading's text, in the heading's own structure element, and is part of its outline title
/// unless <see cref="Heading.BookmarkTitle"/> is set. <c>{chapter}</c> in a running band keeps the
/// title without the number.
/// <para><b>These are refused when the document is saved, before any layout, so the document can
/// be saved again once the cause is fixed:</b> a numbered heading whose <see cref="Heading.Level"/>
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
/// heading. A skipped level outside PDF/UA-1 is not refused: the missing level is the digit 0, so a
/// level-2 heading right after a level-0 heading is <c>1.0.1</c>, whatever the format of level 1.
/// </para>
/// <para>The number is drawn in the style of the heading's first run, without that run's link,
/// whether or not the run draws text. <b>A numbered heading's style is checked before any
/// layout</b>, for what the list above names. A document without numbering behaves as it did
/// before this class existed, so with numbering on a numbered heading whose first run is empty
/// can be refused for a style that the same document without numbering saves. An empty first run
/// in a Standard 14 font under a conformance claim puts the number in that font, and the save
/// reports the unembedded-font diagnostic it reports for any run in that font.</para>
/// <para><b>Once the style is accepted, the number's text is refused or reported as a direct run
/// of the same text in that style would be, and at the same point of the save.</b> The text is
/// the formatted parts with <see cref="Separator"/>, <see cref="Suffix"/> and
/// <see cref="TitleSeparator"/>. What the fallback chain of the style refuses under a claim (see
/// <see cref="Core.TextStyle.FallbackFonts"/>) is refused before any layout, as
/// <see cref="InvalidOperationException"/> naming the heading and its number. What
/// <see cref="Document.StrictDiagnostics"/> turns into a refusal, and any other refusal a run
/// holding that text gets, comes after the layout, so the document cannot be saved again. A
/// character the style cannot draw and nothing refuses is drawn as a run draws it. The same
/// holds for the label of a <see cref="TextRun.HeadingReference(string, Core.TextStyle, bool)"/>,
/// which holds the number and, with the title, <see cref="TitleSeparator"/>. The title it copies
/// is the exception: an unpaired surrogate in it is refused after the layout with
/// <see cref="ArgumentException"/>, as
/// <see cref="TextRun.HeadingReference(string, Core.TextStyle, bool)"/> says.</para>
/// <para><b>A heading with <see cref="Heading.Numbered"/> false takes no part in the numbering,
/// at any level.</b> The level and style refusals above read numbered headings only, because
/// they exist for the number: none can be composed for a level below 0 or above 5, and that
/// heading gets none. The PDF/UA-1 level check reads every heading. A heading at level -1, 6 or 7
/// with <see cref="Heading.Numbered"/> false saves, tagged as it is without numbering.</para>
/// <para>Numbers are worked out afresh on every save and are never stored in a
/// <see cref="Heading"/> or its runs. One heading instance added twice gets a number for each
/// placement. A heading with <see cref="Heading.Numbered"/> false has no number and does not
/// advance any counter. A heading inside an element a caller's own renderer holds is not
/// seen.</para>
/// <para>The letters of <see cref="HeadingNumberFormat.UpperAlpha"/> differ from the repeated
/// letters of a page label from 28 on; see that member.</para>
/// </remarks>
public sealed class HeadingNumbering
{
    private HeadingNumberFormat[] _formats = [HeadingNumberFormat.Decimal];
    private int _start = 1;
    private string _separator = ".";
    private string _titleSeparator = " ";
    private string _suffix = "";

    /// <summary>The format of each level, level 0 first. The default is decimal for every
    /// level.</summary>
    /// <remarks>
    /// <b>A null list, an empty list and a value <see cref="HeadingNumberFormat"/> does not name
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
    public IReadOnlyList<HeadingNumberFormat> Formats
    {
        get => Array.AsReadOnly(_formats);
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count == 0)
                throw new ArgumentException("A numbering needs the format of at least one level.", nameof(value));
            var copy = new HeadingNumberFormat[value.Count];
            for (var i = 0; i < copy.Length; i++)
            {
                if (!Enum.IsDefined(value[i]))
                    throw new ArgumentOutOfRangeException(
                        nameof(value), value[i], $"The format at index {i} is not a HeadingNumberFormat.");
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
    /// <b>A null string, or one with an unpaired surrogate, is refused</b> by this <c>init</c>
    /// accessor, with <see cref="ArgumentNullException"/> and <see cref="ArgumentException"/>
    /// respectively, because a run holding one fails the save after the layout when it is drawn in
    /// an embedded font. An empty string joins the parts without a gap. The text is part of the
    /// number's text, so the class remarks say what else is refused. Do not pass control
    /// characters; their drawing is that of any run text.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate. Raised by this accessor, not by the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, as the class remarks say: before any layout for a character the
    /// fallback chain of the number's style refuses under a claim, in the number or in the
    /// label of a heading reference, drawn in the reference's style.
    /// </exception>
    public string Separator
    {
        get => _separator;
        init => _separator = Text(value);
    }

    /// <summary>The text between the whole number and the heading's text. Default one
    /// space.</summary>
    /// <remarks>
    /// Null, or a string with an unpaired surrogate, is refused by this <c>init</c> accessor with
    /// <see cref="ArgumentNullException"/> or <see cref="ArgumentException"/>, as for
    /// <see cref="Separator"/>. It is drawn after <see cref="Suffix"/>, and is also what a
    /// cross-reference puts between a number and the title it prints. A heading with no text still
    /// gets it, but white space at the end of a line is not drawn, so the text drawn for an empty
    /// heading is the number, the suffix and this text without trailing white space; the outline
    /// title keeps it. The class remarks say what else is refused.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate. Raised by this accessor, not by the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, as the class remarks say: before any layout for a character the
    /// fallback chain of the number's style refuses under a claim, and for the label of a heading
    /// reference that prints the title.
    /// </exception>
    public string TitleSeparator
    {
        get => _titleSeparator;
        init => _titleSeparator = Text(value);
    }

    /// <summary>The text drawn after the whole number, such as a full stop. Default
    /// empty.</summary>
    /// <remarks>
    /// Null, or a string with an unpaired surrogate, is refused by this <c>init</c> accessor with
    /// <see cref="ArgumentNullException"/> or <see cref="ArgumentException"/>, as for
    /// <see cref="Separator"/>. The suffix is drawn and is part of the outline title, but a
    /// cross-reference does not print it: with <c>"."</c> the heading reads <c>1.2.</c> and a
    /// reference to it <c>1.2</c>. The class remarks say what else is refused.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds an unpaired surrogate. Raised by this accessor, not by the save.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="Document.Save(System.IO.Stream)"/> and the other save overloads, not
    /// from this accessor, as the class remarks say: before any layout for a character the
    /// fallback chain of the number's style refuses under a claim.
    /// </exception>
    public string Suffix
    {
        get => _suffix;
        init => _suffix = Text(value);
    }

    // A run holding a lone surrogate in an embedded font fails the save with ArgumentException
    // after the layout. Refused here, as BandZone refuses it, so the save never reaches it.
    private static string Text(string? value)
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

        return value;
    }

    internal HeadingNumberFormat FormatOf(int level) => _formats[Math.Min(level, _formats.Length - 1)];
}
