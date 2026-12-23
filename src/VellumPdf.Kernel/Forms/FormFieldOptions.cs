// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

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
    /// <para>A refused save leaves the document unusable. The validation runs after
    /// <see cref="PdfDocument.Save(System.IO.Stream)"/> marks the document written, so there is
    /// no fixing this value and calling <see cref="PdfDocument.Save(System.IO.Stream)"/> again;
    /// a second call reports that the document has already been written. Correct the value on a
    /// new <see cref="PdfDocument"/> instead.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Raised from <see cref="PdfDocument.Save(System.IO.Stream)"/>,
    /// <see cref="PdfDocument.SaveAsync(System.IO.Stream, System.Threading.CancellationToken)"/>,
    /// or <see cref="PdfDocument.PrepareForSigning(SignaturePlaceholderOptions)"/>, whichever
    /// call serialises the field, rather than from this property, when the size is not finite.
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
}
