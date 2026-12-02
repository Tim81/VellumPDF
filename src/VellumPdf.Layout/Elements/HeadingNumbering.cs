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
/// type stops at <c>H6</c>; a value above 3999 in a Roman level; and, under
/// <see cref="VellumPdf.Document.PdfConformance.PdfUA1"/>, any heading (numbered or not) whose
/// tag skips a level below the previous heading's, or a first heading whose tag is not <c>H1</c>,
/// as ISO 14289-1, 7.4.2 requires. The tag is the one <see cref="Heading.Level"/> gives: levels 0
/// to 4 are <c>H1</c> to <c>H5</c>, and every other level, negative ones included, is <c>H6</c>.
/// All throw <see cref="InvalidOperationException"/> naming the
/// heading. A skipped level outside PDF/UA-1 is not refused: the missing level is the digit 0, so a
/// level-2 heading right after a level-0 heading is <c>1.0.1</c>, whatever the format of level 1.
/// </para>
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
    /// <see cref="ArgumentOutOfRangeException"/>, because no format writes 0 or a negative number.
    /// It applies to every level.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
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
    /// <b>A null string is refused</b> by this <c>init</c> accessor with
    /// <see cref="ArgumentNullException"/>. An empty string joins the parts without a gap. The text
    /// is drawn as run text is, so a character the heading's font cannot draw is refused as in any
    /// run. Do not pass control characters; their drawing is that of any run text.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Separator
    {
        get => _separator;
        init => _separator = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The text between the whole number and the heading's text. Default one
    /// space.</summary>
    /// <remarks>
    /// Null is refused by this <c>init</c> accessor with <see cref="ArgumentNullException"/>. It is
    /// drawn after <see cref="Suffix"/>, and is also what a cross-reference puts between a number
    /// and the title it prints. A heading with no text still gets it, so the drawn text of an
    /// empty heading is the number followed by this text.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string TitleSeparator
    {
        get => _titleSeparator;
        init => _titleSeparator = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>The text drawn after the whole number, such as a full stop. Default
    /// empty.</summary>
    /// <remarks>
    /// Null is refused by this <c>init</c> accessor with <see cref="ArgumentNullException"/>. The
    /// suffix is drawn and is part of the outline title, but a cross-reference does not print it:
    /// with <c>"."</c> the heading reads <c>1.2.</c> and a reference to it <c>1.2</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Suffix
    {
        get => _suffix;
        init => _suffix = value ?? throw new ArgumentNullException(nameof(value));
    }

    internal HeadingNumberFormat FormatOf(int level) => _formats[Math.Min(level, _formats.Length - 1)];
}
