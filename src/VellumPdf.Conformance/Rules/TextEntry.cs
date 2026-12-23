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
        var bytes = context.Resolve(dict.Get(key)) switch
        {
            PdfLiteralString s => s.Bytes.Span,
            PdfHexString s => s.Bytes.Span,
            _ => default,
        };
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            bytes = bytes[2..];
        else if (bytes.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            bytes = bytes[3..];
        return !bytes.IsEmpty;
    }
}
