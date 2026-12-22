// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Core;

/// <summary>The syntax of a language tag, RFC 5646 section 2.1.</summary>
internal static class Rfc5646
{
    // The "irregular" production: tags that do not follow the langtag grammar. The "regular" grandfathered tags do.
    private static readonly string[] Irregular =
    [
        "en-GB-oed", "i-ami", "i-bnn", "i-default", "i-enochian", "i-hak", "i-klingon", "i-lux", "i-mingo",
        "i-navajo", "i-pwn", "i-tao", "i-tay", "i-tsu", "sgn-BE-FR", "sgn-BE-NL", "sgn-CH-DE",
    ];

    /// <summary>
    /// Whether <paramref name="tag"/> is well-formed (section 2.2.9): it matches the ABNF. No subtag is looked up
    /// in the registry.
    /// </summary>
    internal static bool IsWellFormed(string tag)
    {
        // Ordinal: a culture or invariant comparison matches U+212A, the Kelvin sign, to "k".
        foreach (var irregular in Irregular)
        {
            if (string.Equals(tag, irregular, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        var parts = tag.Split('-');
        foreach (var part in parts)
        {
            if (part.Length is 0 or > 8 || !All(part, char.IsAsciiLetterOrDigit))
                return false;
        }

        if (IsX(parts[0]))
            return parts.Length > 1;

        var i = 0;
        var language = parts[i++];
        if (language.Length < 2 || !All(language, char.IsAsciiLetter))
            return false;
        if (language.Length <= 3)
        {
            for (var extlang = 0; extlang < 3 && Is(parts, i, 3, char.IsAsciiLetter); extlang++)
                i++;
        }

        if (Is(parts, i, 4, char.IsAsciiLetter))
            i++; // script
        if (Is(parts, i, 2, char.IsAsciiLetter) || Is(parts, i, 3, char.IsAsciiDigit))
            i++; // region
        while (i < parts.Length && (parts[i].Length >= 5 || (parts[i].Length == 4 && char.IsAsciiDigit(parts[i][0]))))
            i++; // variant

        while (i < parts.Length && parts[i].Length == 1 && !IsX(parts[i]))
        {
            i++; // the singleton of an extension, which needs a subtag of two or more
            var first = i;
            while (i < parts.Length && parts[i].Length >= 2)
                i++;
            if (i == first)
                return false;
        }

        if (i < parts.Length && IsX(parts[i]))
            return i + 1 < parts.Length; // private use: the subtags after it were checked above

        return i == parts.Length;
    }

    private static bool IsX(string part) => part is "x" or "X";

    private static bool Is(string[] parts, int i, int length, Func<char, bool> inClass) =>
        i < parts.Length && parts[i].Length == length && All(parts[i], inClass);

    private static bool All(string part, Func<char, bool> inClass)
    {
        foreach (var c in part)
        {
            if (!inClass(c))
                return false;
        }

        return true;
    }
}
