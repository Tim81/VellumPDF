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
    private const char Escape = '\u001B';

    /// <summary>
    /// A key that is equal, compared ordinally, for two strings that stand for the same text.
    /// UTF-16BE and UTF-8 are told by their byte order marks, and everything else is
    /// PDFDocEncoding. Language escape sequences are no part of the text. A string that does not
    /// decode (UTF-16BE of an odd length, or UTF-8 that is not well formed) is equal only to the
    /// same bytes, so that two damaged strings are not merged by replacement characters. Nothing is
    /// normalized: a precomposed letter and its decomposed form differ.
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
            return TextKey(units, lettersPerUnit: 2);
        }

        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            var body = bytes[3..];
            return Utf8.IsValid(body)
                ? TextKey(Encoding.UTF8.GetString(body), lettersPerUnit: 1)
                : RawKey(bytes);
        }

        var text = new char[bytes.Length];
        for (var i = 0; i < text.Length; i++)
            text[i] = PdfDocEncoding.Decode(bytes[i]);
        return "T" + new string(text);
    }

    private static string RawKey(ReadOnlySpan<byte> bytes) => "B" + Convert.ToHexString(bytes);

    // The text without its language escape sequences. In UTF-16BE the two ASCII letters of a code
    // are the two bytes of one code unit; in UTF-8 each is a character of its own.
    private static string TextKey(ReadOnlySpan<char> units, int lettersPerUnit)
    {
        var text = new StringBuilder("T", units.Length + 1);
        for (var i = 0; i < units.Length; i++)
        {
            var end = units[i] == Escape ? EscapeEnd(units, i, lettersPerUnit) : -1;
            if (end < 0)
                text.Append(units[i]);
            else
                i = end;
        }

        return text.ToString();
    }

    // The index of the closing ESCAPE of the sequence that opens at `start`, or -1 when no
    // well-formed one does: a language code of two letters, optionally a country code of two.
    private static int EscapeEnd(ReadOnlySpan<char> units, int start, int lettersPerUnit)
    {
        var codeLength = 2 / lettersPerUnit;
        for (var codes = 1; codes <= 2; codes++)
        {
            var end = start + 1 + (codes * codeLength);
            if (end >= units.Length || units[end] != Escape)
                continue;
            for (var i = start + 1; i < end; i++)
                if (!IsCode(units[i], lettersPerUnit))
                    return -1;
            return end;
        }

        return -1;
    }

    private static bool IsCode(char unit, int lettersPerUnit) => lettersPerUnit == 1
        ? char.IsAsciiLetter(unit)
        : char.IsAsciiLetter((char)(unit >> 8)) && char.IsAsciiLetter((char)(unit & 0xFF));
}
