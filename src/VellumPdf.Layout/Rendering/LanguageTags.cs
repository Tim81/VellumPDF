// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// The check of a language identifier that ISO 32000-1:2008, 14.9.2.2 sets: the empty text string, or
/// a Language-Tag as RFC 3066, section 2.1 defines it. PDF/A-2 and PDF/UA-1 are built on ISO 32000-1,
/// which names RFC 3066, so this is the grammar of that RFC and not of its successors.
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
