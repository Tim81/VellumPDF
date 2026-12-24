// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules;

/// <summary>A text entry of a dictionary, for the rules that ask whether it holds a text.</summary>
internal static class TextEntry
{
    /// <summary>
    /// Whether <paramref name="key"/> resolves to a string with at least one byte after a UTF-16BE
    /// or UTF-8 byte order mark. A missing entry and a value that is no string hold none.
    /// </summary>
    internal static bool HasText(PreflightContext context, PdfDictionary dict, PdfName key)
    {
        var bytes = Bytes(context, dict, key);
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            bytes = bytes[2..];
        else if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            bytes = bytes[3..];
        return !bytes.IsEmpty;
    }

    /// <summary>
    /// Whether <paramref name="key"/> resolves to a string that begins with a language escape, which
    /// declares the language of its text in place of any <c>/Lang</c> (ISO 32000-1, 14.9.2.1).
    /// </summary>
    internal static bool StartsWithLanguageEscape(PreflightContext context, PdfDictionary dict, PdfName key) =>
        StartsWithLanguageEscape(Bytes(context, dict, key));

    /// <summary>
    /// The form of ISO 32000-1, 7.9.2.2: in a UTF-16BE string, U+001B, the two letters of a
    /// language code, optionally the two letters of a country code, and U+001B.
    /// </summary>
    internal static bool StartsWithLanguageEscape(ReadOnlySpan<byte> bytes)
    {
        if (!bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF, 0x00, 0x1B]))
            return false;
        var code = bytes[4..];
        return IsEnd(code, 2) || IsEnd(code, 4);

        static bool IsEnd(ReadOnlySpan<byte> code, int letters)
        {
            if (code.Length < letters + 2 || code[letters] != 0x00 || code[letters + 1] != 0x1B)
                return false;
            foreach (var b in code[..letters])
            {
                if (!char.IsAsciiLetter((char)b))
                    return false;
            }

            return true;
        }
    }

    private static ReadOnlySpan<byte> Bytes(PreflightContext context, PdfDictionary dict, PdfName key) =>
        context.Resolve(dict.Get(key)) switch
        {
            PdfLiteralString s => s.Bytes.Span,
            PdfHexString s => s.Bytes.Span,
            _ => default,
        };
}
