// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Core;

/// <summary>
/// PDF literal string object written as (…) with balanced-parenthesis and
/// backslash escaping (ISO 32000-2 §7.3.4.2).
/// </summary>
public sealed class PdfLiteralString : PdfObject
{
    /// <summary>The raw (unescaped) string bytes.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>Creates a literal string from the given raw bytes.</summary>
    public PdfLiteralString(ReadOnlyMemory<byte> bytes) => Bytes = bytes;

    /// <summary>
    /// Encodes <paramref name="value"/> as UTF-16BE with a byte order mark, the form of a PDF text
    /// string (ISO 32000-2, 7.9.2.2.1) the document information, outline titles, page-label
    /// prefixes and <c>/Alt</c> use, except where
    /// <see cref="VellumPdf.Document.PdfDocument.Save(System.IO.Stream)"/> says one byte a character.
    /// </summary>
    /// <remarks>
    /// <strong>An unpaired surrogate is written as U+FFFD.</strong> It is not a character, and its
    /// two bytes would not be well-formed UTF-16BE, which 7.9.2.2.1 requires of a string that begins
    /// with the byte order mark. A well-formed value keeps its bytes. The call does not throw for
    /// one; the empty string is written as the byte order mark alone.
    /// <para><strong>Do not pass</strong> a string with an unpaired surrogate. It is accepted and
    /// substituted today; version 3.0 will refuse it.</para>
    /// </remarks>
    /// <param name="value">The text to encode. <b>Do not pass null</b>: it throws
    /// <see cref="NullReferenceException"/>, as it did before the substitution, and version 3.0 will
    /// throw <see cref="ArgumentNullException"/>.</param>
    public static PdfLiteralString FromUnicode(string value)
    {
        // The length is read first so that null keeps the exception 2.3.3 threw, which a test pins.
        _ = value.Length;
        return Utf16WithMark(value);
    }

    /// <summary>
    /// Encodes <paramref name="value"/> as a PDF text string (ISO 32000-2, 7.9.2.2): one byte per
    /// character when every character is U+0009, U+000A, U+000D, U+0020 to U+007E, or U+00A1 to
    /// U+00FF except U+00AD, unless the value begins with U+00FE U+00FF or U+00EF U+00BB U+00BF,
    /// otherwise UTF-16BE with a byte order mark.
    /// </summary>
    /// <remarks>
    /// No well-formed character is substituted, which is what separates this from
    /// <c>Encoding.Latin1.GetBytes</c>: that encoder's fallback rewrites a character it cannot
    /// encode into a look-alike (U+0141 becomes <c>L</c>, U+2014 becomes <c>-</c>) and reports
    /// nothing. A lone surrogate, which is not a character, is written as U+FFFD.
    ///
    /// Latin-1 and PDFDocEncoding give the same byte for U+0020 to U+007E and for U+00A1 to U+00FF
    /// except U+00AD, so ASCII and Western European text is written one byte per character. Table
    /// D.3 of ISO 32000-2 lists the differences: 0x18 to 0x1F are BREVE through SMALL TILDE, 0x80
    /// to 0x9E are BULLET through the z with caron, 0xA0 is U+20AC ("0xa0 0240 U+20AC") where
    /// Latin-1 has the no-break space. The same table marks as Undefined 0x00 to 0x08, 0x0B, 0x0C,
    /// 0x0E to 0x17, 0x7F, 0x9F and 0xAD; 0x09, 0x0A and 0x0D are defined (CHARACTER TABULATION,
    /// LINE FEED, CARRIAGE RETURN, each with the note SR). A value holding any of those, or U+0080
    /// to U+00A0, takes the UTF-16BE form rather than a byte a reader would show as another
    /// character, or as none: 7.9.2.2.1 allows only PDFDocEncoding, UTF-16BE and UTF-8 for a text
    /// string, and a byte the first leaves undefined has no meaning in it.
    ///
    /// A value that starts with the bytes of a byte order mark (U+00FE U+00FF, or U+00EF U+00BB
    /// U+00BF) also takes the UTF-16BE form, since PDFDocEncoding cannot begin that way (7.9.2.2.1,
    /// NOTE 3 and 4). U+001B is not special-cased: in the UTF-16BE form it is written as it stands,
    /// and a reader takes it for the start of a language escape sequence (7.9.2.2.2).
    /// </remarks>
    internal static PdfLiteralString FromTextString(string value)
    {
        return IsOneByte(value)
            ? new PdfLiteralString(System.Text.Encoding.Latin1.GetBytes(value))
            : Utf16WithMark(value);
    }

    // Whether FromTextString writes one byte per character.
    private static bool IsOneByte(string value)
    {
        foreach (var c in value)
        {
            var sameInBoth = c is (char)0x09 or (char)0x0A or (char)0x0D
                or (>= (char)0x20 and <= (char)0x7E)
                or (>= (char)0xA1 and <= (char)0xFF and not (char)0xAD);
            if (!sameInBoth)
                return false;
        }

        // 0xFE 0xFF (thorn, ydieresis) is the UTF-16BE mark and 0xEF 0xBB 0xBF (idieresis,
        // guillemotright, questiondown) the UTF-8 one: a reader would take either for the mark.
        if (value.Length >= 2 && value[0] == (char)0xFE && value[1] == (char)0xFF)
            return false;
        return !(value.Length >= 3 && value[0] == (char)0xEF && value[1] == (char)0xBB
            && value[2] == (char)0xBF);
    }

    /// <summary>The bytes of the string <see cref="FromTextString"/> makes.</summary>
    internal static long TextStringBytes(string value) => IsOneByte(value) ? value.Length : UnicodeBytes(value);

    /// <summary>The bytes of the string <see cref="FromUnicode"/> makes.</summary>
    internal static long UnicodeBytes(string value) => 2 + (2L * value.Length);

    /// <summary>What a refusal adds after the size of a string written as UTF-16BE.</summary>
    internal const string InUtf16 = ", in UTF-16";

    /// <summary><see cref="InUtf16"/> or nothing: <paramref name="bytes"/>, one a character, is the other form.</summary>
    internal static string FormOf(string value, long bytes) => bytes == value.Length ? "" : InUtf16;

    /// <summary>
    /// The string <see cref="FromUnicode"/> makes, except where <paramref name="limitApplies"/> and that form is over
    /// the 32,767 bytes of ISO 19005-2, 6.1.13: then the form of <see cref="FromTextString"/>, which holds the same
    /// text and can be half as long (#666).
    /// </summary>
    internal static PdfLiteralString FromUnicodeWithin(string value, bool limitApplies) =>
        limitApplies && UnicodeBytes(value) > PdfALimits.MaxStringBytes ? FromTextString(value) : FromUnicode(value);

    /// <summary>The bytes of the string <see cref="FromUnicodeWithin"/> makes under a claim.</summary>
    internal static long BytesWithin(string value) =>
        UnicodeBytes(value) > PdfALimits.MaxStringBytes ? TextStringBytes(value) : UnicodeBytes(value);

    /// <summary>
    /// The plain bytes when every character is U+0020 to U+007E, otherwise UTF-16BE with a byte
    /// order mark: the form of the strings in a marked-content property list, and of the catalog's
    /// and a structure element's <c>/Lang</c>.
    /// </summary>
    internal static PdfLiteralString FromAsciiOrUnicode(string value) =>
        value.AsSpan().ContainsAnyExceptInRange(' ', '~')
            ? Utf16WithMark(value)
            : new PdfLiteralString(System.Text.Encoding.ASCII.GetBytes(value));

    /// <summary>The bytes of the string <see cref="FromAsciiOrUnicode"/> makes, before the escapes of a literal.</summary>
    internal static long AsciiOrUnicodeBytes(string value) =>
        value.AsSpan().ContainsAnyExceptInRange(' ', '~') ? UnicodeBytes(value) : value.Length;

    // The encoder writes U+FFFD for a lone surrogate, which a reader shows as a replacement
    // character, where copying the code unit would reach the file as ill-formed UTF-16BE.
    private static PdfLiteralString Utf16WithMark(string value)
    {
        var body = System.Text.Encoding.BigEndianUnicode.GetBytes(value);
        var bytes = new byte[2 + body.Length];
        bytes[0] = 0xFE;
        bytes[1] = 0xFF;
        body.CopyTo(bytes, 2);
        return new PdfLiteralString(bytes);
    }

    /// <inheritdoc />
    public override void WriteTo(PdfWriter writer)
    {
        // When an encryptor is active, encrypt the raw bytes first and then
        // write the escaped result. The (…) delimiters wrap the encrypted payload.
        var payload = writer.Encryptor is { } enc
            ? enc.Encrypt(Bytes.Span)
            : Bytes.Span.ToArray();

        writer.WriteByte((byte)'(');
        foreach (var b in payload.AsSpan())
        {
            switch (b)
            {
                case (byte)'(': writer.WriteByte((byte)'\\'); writer.WriteByte((byte)'('); break;
                case (byte)')': writer.WriteByte((byte)'\\'); writer.WriteByte((byte)')'); break;
                case (byte)'\\': writer.WriteByte((byte)'\\'); writer.WriteByte((byte)'\\'); break;
                case 0x0A: writer.WriteByte((byte)'\\'); writer.WriteByte((byte)'n'); break;
                case 0x0D: writer.WriteByte((byte)'\\'); writer.WriteByte((byte)'r'); break;
                default: writer.WriteByte(b); break;
            }
        }
        writer.WriteByte((byte)')');
    }
}
