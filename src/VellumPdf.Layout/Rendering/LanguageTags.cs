// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The check of a language identifier that ISO 32000-1:2008, 14.9.2.2 sets: the empty text string, or
/// a Language-Tag as RFC 3066, section 2.1 defines it. PDF/A-2 and PDF/UA-1 are built on ISO 32000-1,
/// which names RFC 3066, so <see cref="IsLanguageTag"/> is the grammar of that RFC and not of its
/// successors. <see cref="Require"/> applies the successor, BCP 47.
/// </summary>
/// <remarks>
/// The grammar, with ALPHA and DIGIT as RFC 2234 defines them (ASCII letters, either case, and the
/// digits 0 to 9):
/// <code>
/// Language-Tag   = Primary-subtag *( "-" Subtag )
/// Primary-subtag = 1*8ALPHA
/// Subtag         = 1*8(ALPHA / DIGIT)
/// </code>
/// A tag is case-insensitive (RFC 3066, 2.1; ISO 32000-1, 14.9.2.2), so the check does not look at
/// case. It checks the form only: no registry is read, so <c>xx-YY</c> passes and <c>en-1</c> passes
/// as well, as the grammar has it.
/// </remarks>
internal static class LanguageTags
{
    private const int MaxSubtag = 8;

    /// <summary>
    /// The check of a Language member that refuses a bad value (#813), which
    /// <see cref="Elements.Paragraph.Language"/> and the other older members do not apply.
    /// Returns <paramref name="value"/> as given. Null, empty and white space pass: nothing is
    /// written for them. Anything else has to be well-formed by RFC 5646, section 2.1 (BCP 47,
    /// which ISO 32000-2, 14.9.2.2 names) after the trim the writer applies. Every such tag is
    /// also a Language-Tag of RFC 3066, which ISO 32000-1, 14.9.2.2 names.
    /// </summary>
    internal static string? Require(string? value, string owner, string property)
    {
        var written = value?.Trim();
        if (!string.IsNullOrEmpty(written) && !Rfc5646.IsWellFormed(written))
        {
            throw new ArgumentException(
                $"{owner}.{property} \"{NameRules.Quote(written)}\" is not a well-formed language tag (RFC 5646, section 2.1: BCP 47, " +
                "which ISO 32000-2:2020, 14.9.2.2 names). Write a tag such as \"en\", \"nl-NL\" or \"zh-Hant-TW\", " +
                "or leave Language null.",
                property);
        }

        return value;
    }

    /// <summary>
    /// Whether <paramref name="tag"/>, as it would be written (after the trim the writer applies), is
    /// a Language-Tag. The empty string is not one, and the caller does not ask about it: 14.9.2.2
    /// allows it as the language "unknown".
    /// </summary>
    internal static bool IsLanguageTag(ReadOnlySpan<char> tag)
    {
        var length = 0;
        var subtag = 0;
        for (var i = 0; i < tag.Length; i++)
        {
            var c = tag[i];
            if (c == '-')
            {
                if (length == 0) return false; // an empty Primary-subtag or Subtag
                length = 0;
                subtag++;
                continue;
            }

            var letter = c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
            var digit = c is >= '0' and <= '9';
            if (!(letter || (digit && subtag > 0))) return false; // the Primary-subtag is letters only
            if (++length > MaxSubtag) return false;
        }

        return length > 0; // a trailing "-" or an empty tag
    }
}
