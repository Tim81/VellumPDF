// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

// The language of words shown from elsewhere: a heading title or the word before a caption number
// in a reference, and the word before a caption or heading number (#957, #1055, #1056;
// ISO 14289-1, 7.2).
internal static class LabelLanguages
{
    /// <summary>
    /// The language to declare round a label, or null when none is.
    /// <paramref name="title"/> is <see cref="TextStyle.LabelLanguage"/> and
    /// <paramref name="holder"/> the language of the element that holds the label. Each falls back to
    /// the document's when it is null or white space. None is declared in an untagged context, for a
    /// label of numbers alone, for a language that is the holder's, or for one that is unknown or is
    /// no tag the canvas writes.
    /// </summary>
    internal static string? Declared(string? title, string? holder, DrawContext ctx)
    {
        if (title is null || !ctx.Tagged) return null;

        var document = ctx.DocumentLanguage;
        var language = Trimmed(title) ?? Trimmed(document);
        if (language is null || !Rfc5646.IsWellFormed(language)) return null;

        return string.Equals(language, Trimmed(holder) ?? Trimmed(document), StringComparison.OrdinalIgnoreCase)
            ? null
            : language;
    }

    private static string? Trimmed(string? tag) => string.IsNullOrWhiteSpace(tag) ? null : tag.Trim();
}
