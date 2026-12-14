// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace VellumPdf.Core;

/// <summary>
/// What a caller-supplied or font-supplied name may be before the library writes it. Names parsed from
/// a file are not judged here: <see cref="PdfName"/> keeps accepting any bytes a reader finds.
/// </summary>
internal static class NameRules
{
    /// <summary>The longest name ISO 19005-2, 6.1.13 allows, in bytes after <c>#</c> expansion.</summary>
    internal const int MaxPdfABytes = 127;

    /// <summary>The bytes <see cref="PdfName.WriteTo"/> writes before escaping: Latin-1, with <c>?</c> for a character above U+00FF.</summary>
    internal static byte[] WrittenBytes(string name) => Encoding.Latin1.GetBytes(name);

    /// <summary>ISO 32000-2, 7.3.5: a name holds any character code except null (U+0000).</summary>
    internal static void RefuseNull(string? name, string paramName)
    {
        if (name is not null && name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"The name '{Printable(name)}' holds the null character, which a PDF name cannot hold (ISO 32000-2, 7.3.5).",
                paramName);
        }
    }

    /// <summary>
    /// Why <paramref name="name"/> cannot be written under a PDF/A claim, or <see langword="null"/>.
    /// A font name also has to be ASCII, the part of UTF-8 (ISO 19005-2, 6.1.8) that every checker reads alike; any name
    /// has to be at most 127 bytes (6.1.13).
    /// </summary>
    internal static string? PdfARefusal(string name, bool fontName)
    {
        var bytes = WrittenBytes(name);
        if (bytes.Length > MaxPdfABytes)
            return $"is {bytes.Length} bytes, and ISO 19005-2, 6.1.13 allows no name longer than {MaxPdfABytes}";
        if (!fontName)
            return null;
        // Measured with veraPDF 1.30.4: a name made of the bytes C3 A9, valid UTF-8, still fails 6.1.8-1, so
        // the rule is narrower than the clause reads. A font name outside ASCII does not follow the OpenType
        // name table's rule for name ID 6 either, so it is refused rather than written as a file that fails.
        if (name.Any(c => c > 0x7F))
            return "holds a character outside ASCII, which neither the OpenType name table (name ID 6) allows nor veraPDF 1.30.4 accepts under ISO 19005-2, 6.1.8";
        return null;
    }

    internal static string Printable(string name) => name.Replace("\0", "\\0", StringComparison.Ordinal);
}
