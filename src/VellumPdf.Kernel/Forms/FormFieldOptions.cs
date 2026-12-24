// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;

namespace VellumPdf.Forms;

/// <summary>
/// Optional appearance and behaviour settings for AcroForm fields.
/// </summary>
public sealed class FormFieldOptions
{
    /// <summary>Font size in points for the field's default appearance. Must be finite. Default is 12.</summary>
    /// <remarks>
    /// A non-finite size is refused. <see cref="PdfDocument.Save(System.IO.Stream)"/>,
    /// <see cref="PdfDocument.SaveAsync(System.IO.Stream, System.Threading.CancellationToken)"/>,
    /// and <see cref="PdfDocument.PrepareForSigning(SignaturePlaceholderOptions)"/> each throw
    /// <see cref="InvalidOperationException"/> naming the field and the size, because neither
    /// <c>NaN</c> nor either infinity is a PDF number (ISO 32000-2, 7.3.3) and so none of them is
    /// a valid <c>Tf</c> operand.
    /// <para><b>A size written as zero is chosen from the rectangle.</b> Sizes are written to three
    /// decimal places, so this covers a value that rounds to zero. A text field, a choice field and
    /// a push button take the size from the field's height, and smaller where the text would not fit
    /// its width, within 4 to 12 points; text that does not fit at 4 points is clipped. A check box
    /// and a radio button take it from the smaller side of the rectangle.</para>
    /// <para>A negative size is drawn at its magnitude, except that a radio button chooses the size
    /// as for zero. A text field, choice field, push button or check box with no area is written with
    /// the size as given. The <c>/DA</c> string of a text or choice field holds the size as given,
    /// and there a zero means auto size (ISO 32000-2, 12.7.4.3).</para>
    /// <para><b>Do not pass</b> a negative size. It is accepted today; a later major version will
    /// reject it.</para>
    /// <para><b>Under a PDF/A-2 claim a size of magnitude above 3.403 × 10^38 is refused</b>, by
    /// the same calls with <see cref="InvalidOperationException"/>, because ISO 19005-2, 6.1.13
    /// allows no larger real and the file would not comply. Nothing is written by that
    /// refusal.</para>
    /// <para>After a save refuses the size, build a new <see cref="PdfDocument"/> with the value corrected: no member
    /// changes the size of a field already added. A document refused for the PDF/A-2 limit can also be saved as it is
    /// once <see cref="PdfDocument.Conformance"/> is <see cref="PdfConformance.None"/>. One refused for a size that is not
    /// finite refuses again or reports that it has already been written.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="PdfDocument.Save(System.IO.Stream)"/>,
    /// <see cref="PdfDocument.SaveAsync(System.IO.Stream, System.Threading.CancellationToken)"/>,
    /// or <see cref="PdfDocument.PrepareForSigning(SignaturePlaceholderOptions)"/>, whichever
    /// call serialises the field, rather than from this property, when the size is not finite, or,
    /// under a PDF/A-2 claim, when its magnitude exceeds 3.403 × 10^38.
    /// </exception>
    public double FontSize { get; init; } = 12;

    /// <summary>When true the field is read-only (Ff bit 1).</summary>
    public bool ReadOnly { get; init; }

    /// <summary>When true the field is required (Ff bit 2).</summary>
    public bool Required { get; init; }

    /// <summary>When true a text field accepts multi-line input (Ff bit 13).</summary>
    /// <remarks>
    /// Only <see cref="PdfDocument.AddTextField"/> reads it. A text field whose value holds U+000A,
    /// U+000B, U+000C, U+000D or U+0085 has the flag set even when this is <see langword="false"/>,
    /// so it is multi-line for editing; this object is not changed.
    /// <para><b>Do not</b> pass such a value while this is <see langword="false"/>. It is accepted
    /// today; version 3.0 may refuse it.</para>
    /// </remarks>
    public bool Multiline { get; init; }

    /// <summary>
    /// The alternative field name (<c>/TU</c>), used in place of the field name where the field is
    /// identified to a user, assistive technology included (ISO 32000-2, Table 226). Default is <see langword="null"/>: no <c>/TU</c> is written.
    /// </summary>
    /// <remarks>
    /// <b>A value with nothing visible, U+001B, an unpaired surrogate and more than 16,382
    /// characters are refused.</b> White space, control and format characters count as not
    /// visible, and an empty value has nothing visible. The initializer throws
    /// <see cref="ArgumentException"/>: such a name names nothing,
    /// U+001B starts and ends a language escape (ISO 32000-2, 7.9.2.2.2)
    /// and this member takes text only, a lone surrogate is not a character (ISO 32000-2,
    /// 7.9.2.2.1), and a longer text can pass the 32,767 bytes PDF/A-2 allows a string
    /// (ISO 19005-2, 6.1.13), a limit that holds under every claim.
    /// <para>A radio button group takes one <c>/TU</c>, on the field that holds the buttons. A push
    /// button's caption is not copied into it.</para>
    /// <para>Under a <see cref="PdfConformance.PdfUA1"/> claim a widget also has to be referenced from a
    /// <c>Form</c> element (<see cref="PdfStructElem.AddFormFieldReference(string)"/>), or the save is
    /// refused. A file in which a field shows text still fails ISO 14289-1, 7.21.4.1, because
    /// Helvetica is not embedded. Set <see cref="PdfDocument.Language"/> as well.</para>
    /// </remarks>
    /// <exception cref="ArgumentException">The value is refused.</exception>
    public string? Description
    {
        get;
        init
        {
            if (value is not null)
                RefuseUnusableDescription(value);
            field = value;
        }
    }

    // The longest text whose UTF-16BE form, with its mark, stays within the 32,767 bytes PDF/A-2
    // allows a string (ISO 19005-2, 6.1.13).
    private const int MaxDescriptionLength = 16_382;

    private static void RefuseUnusableDescription(string value)
    {
        // Before the blank check, so that an escape on its own is reported as one, with its index.
        // In a PDF text string, U+001B starts and ends a language escape (ISO 32000-2, 7.9.2.2.2).
        var escape = value.IndexOf('\u001B');
        if (escape >= 0)
        {
            throw new ArgumentException(
                $"FormFieldOptions.Description holds U+001B at index {escape}. In a PDF text string U+001B starts and " +
                "ends a language escape (ISO 32000-2, 7.9.2.2.2), and Description takes text only. Remove it, and " +
                "set the language with PdfDocument.Language.",
                nameof(value));
        }

        if (!HasVisibleCharacter(value))
        {
            var count = value.Length == 1 ? "1 character, not visible" : $"{value.Length} characters, none visible";
            throw new ArgumentException(
                $"FormFieldOptions.Description is blank ({count}). It is written as the " +
                "field's alternative name (/TU, ISO 32000-2, 12.7.4.1), and a blank one names nothing. Pass a text that " +
                "names the field, or leave Description null.",
                nameof(value));
        }

        if (value.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"FormFieldOptions.Description has {value.Length} characters, beginning \"{Start(value)}\"; the limit is " +
                $"{MaxDescriptionLength}. A longer one can pass the 32,767 bytes ISO 19005-2, 6.1.13 allows a string " +
                "in a PDF/A-2 file, so the limit holds with and without that claim. Shorten the text.",
                nameof(value));
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(value[i]))
            {
                throw new ArgumentException(
                    $"FormFieldOptions.Description holds an unpaired surrogate, U+{(int)value[i]:X4}, at index {i}. It is " +
                    "not a character, so the text cannot be written as a PDF text string (ISO 32000-2, 7.9.2.2.1). " +
                    "Remove it or complete the pair.",
                    nameof(value));
            }
        }
    }

    // White space, controls and format characters count as not visible. A lone surrogate reads here as
    // U+FFFD, which counts as visible, so it gets its own refusal.
    private static bool HasVisibleCharacter(string value)
    {
        foreach (var rune in value.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune)
                && Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format))
            {
                return true;
            }
        }

        return false;
    }

    // The first characters of a long value, cut between two characters.
    private static string Start(string value) =>
        value[..(char.IsHighSurrogate(value[39]) ? 39 : 40)] + "...";
}
