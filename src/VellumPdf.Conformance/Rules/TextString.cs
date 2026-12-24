// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Unicode;
using VellumPdf.Reader;

namespace VellumPdf.Conformance.Rules;

/// <summary>
/// The text a PDF text string stands for (ISO 32000-1, 7.9.2.2; UTF-8 from ISO 32000-2, 7.9.2.2),
/// for the rules that ask whether two strings are the same text.
/// </summary>
internal static class TextString
{
    /// <summary>
    /// A key that is equal, compared ordinally, for two strings that stand for the same text.
    /// UTF-16BE and UTF-8 are told by their byte order marks, and everything else is
    /// PDFDocEncoding. A language escape sequence (ISO 32000-1, 7.9.2.2) is decoded like the
    /// characters around it and counted as part of the text, so strings that differ only by one are
    /// not equal. A string that does not decode (UTF-16BE of an odd length, or UTF-8 that is not
    /// well formed) is equal only to the same bytes, so that two damaged strings are not merged by
    /// replacement characters. Nothing is normalized: a precomposed letter and its decomposed form
    /// differ.
    /// </summary>
    internal static string ComparisonKey(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            var body = bytes[2..];
            if (body.Length % 2 != 0)
                return RawKey(bytes);

            // Code units are taken as they are: a lone surrogate stays what it is.
            var units = new char[body.Length / 2];
            for (var i = 0; i < units.Length; i++)
                units[i] = (char)((body[2 * i] << 8) | body[(2 * i) + 1]);
            return "T" + new string(units);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            var body = bytes[3..];
            return Utf8.IsValid(body)
                ? "T" + Encoding.UTF8.GetString(body)
                : RawKey(bytes);
        }

        var text = new char[bytes.Length];
        for (var i = 0; i < text.Length; i++)
            text[i] = PdfDocEncoding.Decode(bytes[i]);
        return "T" + new string(text);
    }

    private static string RawKey(ReadOnlySpan<byte> bytes) => "B" + Convert.ToHexString(bytes);
}
