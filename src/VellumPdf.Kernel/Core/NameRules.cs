// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Unicode;

namespace VellumPdf.Core;

/// <summary>
/// What a caller-supplied or font-supplied name may be before the library writes it. Names parsed from
/// a file are not judged here: <see cref="PdfName"/> keeps accepting any bytes a reader finds.
/// </summary>
internal static class NameRules
{
    /// <summary>The longest name ISO 19005-2, 6.1.13 allows, in bytes after <c>#</c> expansion.</summary>
    internal const int MaxPdfABytes = 127;

    /// <summary>The bytes <see cref="PdfName.WriteTo"/> writes before escaping: Latin-1, with the closest byte or <c>?</c> for a character above U+00FF.</summary>
    internal static byte[] WrittenBytes(string name) => Encoding.Latin1.GetBytes(name);

    /// <summary>
    /// The name as it reads back from the bytes <see cref="WrittenBytes"/> gives: two names are one dictionary
    /// key exactly when their written forms are equal.
    /// </summary>
    internal static string WrittenForm(string name) => Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(name));

    /// <summary>
    /// Records <paramref name="name"/> under its written form in <paramref name="forms"/>, or throws when a different name
    /// already holds that form. ISO 32000-2, 7.3.7 allows a key once in a dictionary, and a character above U+00FF is
    /// written as one Latin-1 byte, so two names that differ only there are one key. The same name twice is not a collision.
    /// One lookup and one insert, so registering n names costs n lookups.
    /// </summary>
    internal static void ClaimForm(Dictionary<string, string> forms, string name, string paramName, string place)
    {
        ArgumentNullException.ThrowIfNull(name, paramName);
        var form = WrittenForm(name);
        if (!forms.TryAdd(form, name) && !string.Equals(forms[form], name, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"The name '{Quote(name)}' is written as the same bytes as '{Quote(forms[form])}' for this {place}, " +
                "because a character above U+00FF is written as one Latin-1 byte, and a dictionary holds one entry per key " +
                "(ISO 32000-2, 7.3.7). Use only characters up to U+00FF in both names.",
                paramName);
        }
    }

    /// <summary>
    /// The sentence both page font refusals give: <paramref name="name"/> and <paramref name="other"/> would be one key
    /// of the page's font dictionary. The names of several canvases, and of the embedded fonts, meet there (#856).
    /// </summary>
    internal static string PageFontClash(string name, string other) =>
        $"'{Quote(name)}' is written as the same bytes as '{Quote(other)}', which the page already holds. " +
        "A character above U+00FF is written as one Latin-1 byte, and a dictionary holds one entry per key " +
        "(ISO 32000-2, 7.3.7).";

    /// <summary>ISO 32000-2, 7.3.5: a name holds any character code except null (U+0000).</summary>
    internal static void RefuseNull(string? name, string paramName)
    {
        if (name is not null && name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"The name '{Quote(name)}' holds the null character, which a PDF name cannot hold (ISO 32000-2, 7.3.5). " +
                "Pass a name without it.",
                paramName);
        }
    }

    /// <summary>
    /// Why <paramref name="name"/> cannot be written under a PDF/A claim, or <see langword="null"/>.
    /// A name is at most 127 bytes as written, <paramref name="prefixBytes"/> included (ISO 19005-2, 6.1.13). A font
    /// name also has to be written as the program's own name and as valid UTF-8 (6.1.8).
    /// </summary>
    internal static string? PdfARefusal(string name, int prefixBytes, bool fontName)
    {
        var bytes = WrittenBytes(name);
        if (bytes.Length + prefixBytes > MaxPdfABytes)
            return $"is {bytes.Length + prefixBytes} bytes, and ISO 19005-2, 6.1.13 allows no name longer than {MaxPdfABytes}";
        if (!fontName)
            return null;
        // A character above U+00FF becomes another byte, so /BaseFont would name a font the program does not. ISO 32000-1,
        // 9.6.3 (TrueType) and 9.7.4 (Type 2 CIDFont) take the name from the name table. For a CFF program, written as
        // a Type 0 CIDFont, 9.7.4 gives the CIDFontName of that program.
        if (name.Any(c => c > 0xFF))
            return "holds a character above U+00FF, which is written as another byte, so the name written differs from the one in the font program (ISO 32000-1, 9.6.3 and 9.7.4)";
        // ISO 19005-2, 6.1.8 (a paraphrase; the clause is read on NEN, not held): a font name has to be valid UTF-8.
        if (!Utf8.IsValid(bytes))
            return "is written as bytes that are not valid UTF-8, which ISO 19005-2, 6.1.8 requires of a font name";
        return null;
    }

    /// <summary>A name for a message: the null character shown, and cut after 40 characters, or after 39 where the 40th is
    /// the first half of a surrogate pair.</summary>
    internal static string Quote(string name)
    {
        var cut = name.Length <= 40 ? name : string.Concat(name.AsSpan(0, char.IsHighSurrogate(name[39]) ? 39 : 40), "...");
        return cut.Replace("\0", "\\0", StringComparison.Ordinal);
    }
}
