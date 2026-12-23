// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Internal: the /Contents of a tagged link. Every description of a link is made by
/// <see cref="Of"/>. A new source of descriptions belongs there.
/// </summary>
internal static class LinkDescription
{
    // The most PdfLinkAnnotation.Contents accepts.
    private const int MaxLength = 16_382;

    /// <summary>
    /// The linked <paramref name="text"/>, or the target when the text is blank; both cleaned.
    /// Null when both are blank.
    /// </summary>
    internal static string? Of(ReadOnlySpan<char> text, string target)
    {
        var description = Clean(text);
        if (description.Length > 0) return description;
        description = Clean(target);
        return description.Length > 0 ? description : null;
    }

    /// <summary>Whether <see cref="Clean"/> would leave nothing of <paramref name="text"/>.</summary>
    internal static bool IsBlank(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            if (!char.IsControl(c) && !char.IsWhiteSpace(c))
                return false;

        return true;
    }

    /// <summary>
    /// <paramref name="text"/> with each run of white space and control characters as one space,
    /// none at either end, each unpaired surrogate as U+FFFD, and cut to 16,382 UTF-16 units
    /// between code points. U+001B is a control character here: in a text string it opens a
    /// language escape (ISO 32000-1, 7.9.2.2).
    /// </summary>
    internal static string Clean(ReadOnlySpan<char> text)
    {
        var cleaned = new StringBuilder(Math.Min(text.Length, MaxLength));
        var space = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                space = cleaned.Length > 0;
                continue;
            }

            var pair = char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            if (cleaned.Length + (space ? 1 : 0) + (pair ? 2 : 1) > MaxLength) break;
            if (space) cleaned.Append(' ');
            space = false;
            if (pair)
                cleaned.Append(c).Append(text[++i]);
            else
                cleaned.Append(char.IsSurrogate(c) ? '\uFFFD' : c);
        }

        return cleaned.ToString();
    }
}
