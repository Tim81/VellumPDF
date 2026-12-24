// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Document;

/// <summary>
/// Non-cryptographic options used when writing the signature-placeholder structure
/// into the PDF body. Consumed by <see cref="PdfDocument.PrepareForSigning"/>.
/// The actual CMS computation lives in <c>VellumPdf.Signing</c>.
/// </summary>
public sealed class SignaturePlaceholderOptions
{
    /// <summary>
    /// PDF signature sub-filter, written as the signature dictionary's <c>/SubFilter</c>. Default
    /// is <see cref="SubFilterEtsiCAdESDetached"/> (PAdES). Use
    /// <see cref="SubFilterAdbePkcs7Detached"/> for legacy compatibility.
    /// </summary>
    /// <remarks>
    /// Validated for the same reason <c>PdfSignatureSettings.SubFilter</c> is: the value goes
    /// straight into <c>/SubFilter</c>, so an unrecognised one produces a signature dictionary
    /// naming a format its CMS content does not match. This is the second public path to that
    /// dictionary — reachable through <see cref="PdfDocument.PrepareForSigning"/> — and leaving it
    /// unvalidated would have held the rule on only one of the two.
    /// </remarks>
    /// <exception cref="ArgumentException">The value is not one of the supported sub-filters.</exception>
    public string SubFilter
    {
        get;
        init
        {
            if (!SupportedSubFilters.Contains(value, StringComparer.Ordinal))
            {
                throw new ArgumentException(
                    $"'{value}' is not a supported signature sub-filter. Use "
                    + $"{string.Join(" or ", SupportedSubFilters.Select(s => $"\"{s}\""))}. The value is "
                    + "written verbatim as the signature dictionary's /SubFilter, so an unrecognised "
                    + "one produces a signature that claims a format its CMS content does not match.",
                    nameof(SubFilter));
            }

            field = value;
        }
    } = SubFilterEtsiCAdESDetached;

    /// <summary><c>ETSI.CAdES.detached</c> — the PAdES sub-filter, and the default.</summary>
    public const string SubFilterEtsiCAdESDetached = "ETSI.CAdES.detached";

    /// <summary><c>adbe.pkcs7.detached</c> — the legacy sub-filter, carrying no ETSI profile obligation.</summary>
    public const string SubFilterAdbePkcs7Detached = "adbe.pkcs7.detached";

    private static readonly string[] SupportedSubFilters =
        [SubFilterEtsiCAdESDetached, SubFilterAdbePkcs7Detached];

    /// <summary>
    /// Reserved space in bytes for the DER-encoded CMS signature blob in the /Contents
    /// hex string. Default is 8192.
    /// </summary>
    /// <remarks>
    /// <strong>Above 32767 is refused under a PDF/A-2 claim.</strong> ISO 19005-2, 6.1.13 allows no
    /// string longer than 32767 bytes and exempts no signature <c>/Contents</c>, and a hex string of
    /// 2n digits is n bytes (ISO 32000-1, 7.3.4.3). <see cref="PdfDocument.PrepareForSigning"/> throws
    /// before anything is written when the document's <see cref="PdfDocument.Conformance"/> is
    /// <see cref="PdfConformance.PdfA2b"/>, <see cref="PdfConformance.PdfA2u"/> or
    /// <see cref="PdfConformance.PdfA2a"/>, because the file would fail its own claim. Without that
    /// claim any size up to the bound below is written as given.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from <see cref="PdfDocument.PrepareForSigning"/> and the signing calls, not from this
    /// property, when the value is negative or above 536,870,894, the largest size whose <c>/Contents</c> placeholder fits in a string, or above 32767 under a PDF/A-2 claim. <c>ParamName</c> is <c>options</c>.
    /// </exception>
    public int EstimatedSignatureSizeBytes { get; init; } = 8192;

    /// <summary>Optional signer name written to /Name in the signature dictionary.</summary>
    /// <remarks>
    /// <strong>No character is rewritten into another.</strong> The value
    /// is written as a PDF text string (ISO 32000-2, Table 255). A value made only of U+0009, U+000A,
    /// U+000D, U+0020 to U+007E, and U+00A1 to U+00FF except U+00AD is written one byte per
    /// character, unless it begins with U+00FE U+00FF or U+00EF U+00BB U+00BF. Any other
    /// value, including one with a character above U+00FF or one of the control codes
    /// PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B, U+000C and U+000E to U+0017),
    /// is written as UTF-16BE with a byte order mark and reaches the file as written.
    /// <para><strong>Do not</strong> pass a lone UTF-16 surrogate or U+001B. A lone surrogate is
    /// not a character and is written as U+FFFD. U+001B is written as it stands, and a reader takes
    /// U+001B inside a UTF-16BE string for the start of a language escape sequence (7.9.2.2.2).
    /// Version 3.0 will refuse both.</para>
    /// <para>A <see langword="null"/> or empty value is ignored: the entry is not written.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the signing call</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the signing call, not from this property, under a
    /// PDF/A-2 claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="VellumPdf.Document.PdfDocument.PrepareForSigning"/>.</exception>
    public string? SignerName { get; init; }

    /// <summary>Optional reason for signing, written to /Reason.</summary>
    /// <remarks>
    /// <strong>No character is rewritten into another.</strong> The value
    /// is written as a PDF text string (ISO 32000-2, Table 255). A value made only of U+0009, U+000A,
    /// U+000D, U+0020 to U+007E, and U+00A1 to U+00FF except U+00AD is written one byte per
    /// character, unless it begins with U+00FE U+00FF or U+00EF U+00BB U+00BF. Any other
    /// value, including one with a character above U+00FF or one of the control codes
    /// PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B, U+000C and U+000E to U+0017),
    /// is written as UTF-16BE with a byte order mark and reaches the file as written.
    /// <para><strong>Do not</strong> pass a lone UTF-16 surrogate or U+001B. A lone surrogate is
    /// not a character and is written as U+FFFD. U+001B is written as it stands, and a reader takes
    /// U+001B inside a UTF-16BE string for the start of a language escape sequence (7.9.2.2.2).
    /// Version 3.0 will refuse both.</para>
    /// <para>A <see langword="null"/> or empty value is ignored: the entry is not written.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the signing call</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the signing call, not from this property, under a
    /// PDF/A-2 claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="VellumPdf.Document.PdfDocument.PrepareForSigning"/>.</exception>
    public string? Reason { get; init; }

    /// <summary>Optional signing location, written to /Location.</summary>
    /// <remarks>
    /// <strong>No character is rewritten into another.</strong> The value
    /// is written as a PDF text string (ISO 32000-2, Table 255). A value made only of U+0009, U+000A,
    /// U+000D, U+0020 to U+007E, and U+00A1 to U+00FF except U+00AD is written one byte per
    /// character, unless it begins with U+00FE U+00FF or U+00EF U+00BB U+00BF. Any other
    /// value, including one with a character above U+00FF or one of the control codes
    /// PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B, U+000C and U+000E to U+0017),
    /// is written as UTF-16BE with a byte order mark and reaches the file as written.
    /// <para><strong>Do not</strong> pass a lone UTF-16 surrogate or U+001B. A lone surrogate is
    /// not a character and is written as U+FFFD. U+001B is written as it stands, and a reader takes
    /// U+001B inside a UTF-16BE string for the start of a language escape sequence (7.9.2.2.2).
    /// Version 3.0 will refuse both.</para>
    /// <para>A <see langword="null"/> or empty value is ignored: the entry is not written.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the signing call</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the signing call, not from this property, under a
    /// PDF/A-2 claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="VellumPdf.Document.PdfDocument.PrepareForSigning"/>.</exception>
    public string? Location { get; init; }

    /// <summary>Optional contact information, written to /ContactInfo.</summary>
    /// <remarks>
    /// <strong>No character is rewritten into another.</strong> The value
    /// is written as a PDF text string (ISO 32000-2, Table 255). A value made only of U+0009, U+000A,
    /// U+000D, U+0020 to U+007E, and U+00A1 to U+00FF except U+00AD is written one byte per
    /// character, unless it begins with U+00FE U+00FF or U+00EF U+00BB U+00BF. Any other
    /// value, including one with a character above U+00FF or one of the control codes
    /// PDFDocEncoding leaves undefined (U+0000 to U+0008, U+000B, U+000C and U+000E to U+0017),
    /// is written as UTF-16BE with a byte order mark and reaches the file as written.
    /// <para><strong>Do not</strong> pass a lone UTF-16 surrogate or U+001B. A lone surrogate is
    /// not a character and is written as U+FFFD. U+001B is written as it stands, and a reader takes
    /// U+001B inside a UTF-16BE string for the start of a language escape sequence (7.9.2.2.2).
    /// Version 3.0 will refuse both.</para>
    /// <para>A <see langword="null"/> or empty value is ignored: the entry is not written.</para>
    /// <para><b>Under a PDF/A-2 claim a value over 32,767 bytes as written is refused by the signing call</b> (ISO
    /// 19005-2, 6.1.13). <b>Do not pass</b> one.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Raised from the signing call, not from this property, under a
    /// PDF/A-2 claim, for a value over 32,767 bytes as written (ISO 19005-2, 6.1.13). See
    /// <see cref="VellumPdf.Document.PdfDocument.PrepareForSigning"/>.</exception>
    public string? ContactInfo { get; init; }

    /// <summary>
    /// Signing time written to /M. When null, <see cref="DateTimeOffset.UtcNow"/> is
    /// used at the time <see cref="PdfDocument.PrepareForSigning"/> is called.
    /// </summary>
    public DateTimeOffset? SigningTime { get; init; }

    /// <summary>
    /// Zero-based index of the page to which the invisible signature widget annotation
    /// is added. Default is 0 (the first page). The caller is responsible for ensuring
    /// this is a valid page index; <see cref="PdfDocument.PrepareForSigning"/> throws
    /// <see cref="ArgumentOutOfRangeException"/> if the value is out of range.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Raised from <see cref="PdfDocument.PrepareForSigning"/> and the signing calls, not from this
    /// property, when the value is negative or not a page of the document. <c>ParamName</c> is <c>options</c>.
    /// </exception>
    public int SignaturePage { get; init; } = 0;
}
