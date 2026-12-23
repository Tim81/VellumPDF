// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>How an element reads the white space of its text before it reaches glyph lookup.</summary>
internal enum FallbackTextRule
{
    /// <summary>Every white-space character except the no-break spaces draws as U+0020: a
    /// paragraph, a heading, a list item and a note.</summary>
    Paragraph,

    /// <summary>Only a control space draws as U+0020; a space separator draws as itself: a table
    /// cell.</summary>
    Cell,

    /// <summary>The text is exactly what is drawn: a piece the emitter is about to write.</summary>
    Drawn,
}

/// <summary>
/// Where a refused style or character sits, for a message. It is a value that costs nothing to pass
/// and builds its text only when a refusal is raised, so a check that passes allocates no string.
/// </summary>
internal readonly record struct FallbackSite(
    ElementSite Element, string? Label = null, string? Tail = null, int Zone = -1, int Run = -1, bool Marker = false)
{
    public static implicit operator FallbackSite(string label) => new(default, label);

    public override string ToString()
    {
        var text = Label ?? Element.ToString();
        if (Tail is not null) text += Tail;
        if (Zone >= 0) text += ", zone " + Zone.ToString(CultureInfo.InvariantCulture);
        if (Run >= 0) text += ", run " + Run.ToString(CultureInfo.InvariantCulture);
        if (Marker) text += ", marker";
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}

/// <summary>
/// What the save refuses about a style that holds a fallback chain: the same checks run over the
/// elements before any layout (so the document stays saveable) and again as the emitter writes
/// text (for what only drawing knows: a band's cut text, a page reference's label, a renderer of
/// the caller's).
/// </summary>
internal static class FallbackChecks
{
    internal static string ClaimName(PdfConformance claim) => claim switch
    {
        PdfConformance.PdfA2b => "PDF/A-2b",
        PdfConformance.PdfA2u => "PDF/A-2u",
        PdfConformance.PdfA2a => "PDF/A-2a",
        PdfConformance.PdfUA1 => "PDF/UA-1",
        _ => claim.ToString(),
    };

    private static string Clause(PdfConformance claim, string pdfa, string pdfua) =>
        claim == PdfConformance.PdfUA1 ? "ISO 14289-1:2014, " + pdfua : "ISO 19005-2:2011, " + pdfa;

    /// <summary>
    /// A style's chain against its document: an entry another document embedded, a primary font a
    /// chain cannot extend, and a Standard 14 primary under a claim. Throws for the first failure.
    /// </summary>
    internal static void CheckStyle(TextStyle style, object? document, PdfConformance claim, FallbackSite site)
    {
        if (document is not null)
        {
            var chain = style.FallbackFontArray;
            for (var k = 0; k < chain.Length; k++)
            {
                if (ReferenceEquals(chain[k].Owner, document)) continue;
                throw new ArgumentException(
                    $"{site} gives its style a fallback font (index {k.ToString(CultureInfo.InvariantCulture)}, "
                    + $"{chain[k].PostScriptName} ({chain[k].ResourceName})) that another document embedded. "
                    + "Embed the font through the document that saves the page and pass that handle.",
                    "FallbackFonts");
            }
        }

        var primary = style.FontRef;
        if (primary.IsEmbedded) return;

        var font = primary.Standard14;
        if (!Enum.IsDefined(font) || font is Standard14.Symbol or Standard14.ZapfDingbats)
            throw new InvalidOperationException(
                $"{site} gives a style a fallback chain and sets its FontRef to "
                + (Enum.IsDefined(font) ? font.ToString() : $"the undefined Standard-14 value {(int)font}")
                + ", which cannot take one: the chain is tried in order after a font whose coverage and widths the library knows. "
                + "Set the style's FontRef to an embedded font or to another Standard 14 font, or remove FallbackFonts.");

        if (claim == PdfConformance.None) return;

        throw new InvalidOperationException(
            $"{site} gives a style a fallback chain and sets its FontRef to {new PdfFontResource(font, "F").BaseFontName}, "
            + $"which is not embedded, and the document claims {ClaimName(claim)}. "
            + $"{Clause(claim, "6.2.11.4.1", "7.21.4.1")} requires every font it uses to be embedded. "
            + "Set the style's FontRef to an embedded font, or set Document.Conformance to None.");
    }

    internal static bool IsPrivateUse(int scalar) =>
        scalar is >= 0xE000 and <= 0xF8FF or >= 0xF0000 and <= 0xFFFFD or >= 0x100000 and <= 0x10FFFD;

    /// <summary>
    /// The characters of <paramref name="text"/> that <paramref name="claim"/> refuses in a chained
    /// style, in order: a ToUnicode value the clause forbids, a private-use character under
    /// PDF/A-2a in text with no ActualText, and a character no font of the chain covers. Throws
    /// for the first. Nothing is registered with any font.
    /// </summary>
    internal static void CheckText(
        TextStyle style, string text, int start, int length, FallbackTextRule rule, PdfConformance claim, FallbackSite site,
        bool replaced = false)
    {
        if (claim == PdfConformance.None) return;

        var toUnicode = ToUnicodeValues.ClaimNeedsToUnicode(claim);
        var end = start + length;
        for (var i = start; i < end;)
        {
            var c = text[i];
            var units = 1;
            int scalar;
            if (char.IsHighSurrogate(c) && i + 1 < end && char.IsLowSurrogate(text[i + 1]))
            {
                scalar = char.ConvertToUtf32(c, text[i + 1]);
                units = 2;
            }
            else if (char.IsSurrogate(c))
            {
                // Measuring refuses it on an embedded primary; the emitter draws U+FFFD.
                i++;
                continue;
            }
            else
            {
                scalar = c;
            }

            var at = i;
            i += units;
            if (c is '\r' or '\n') continue;
            if (rule == FallbackTextRule.Paragraph
                && char.IsWhiteSpace(c)
                && !NoBreakSpaces.IsNoBreakSpace(c))
                scalar = ' ';
            else if (rule == FallbackTextRule.Cell && LayoutText.IsControlSpace(c))
                scalar = ' ';

            if (toUnicode && ToUnicodeValues.IsForbidden(scalar))
                throw new InvalidOperationException(
                    $"{site} holds U+{scalar:X4} at index {at.ToString(CultureInfo.InvariantCulture)} of its text in a style with a fallback chain, and the document claims {ClaimName(claim)}. "
                    + $"{Clause(claim, "6.2.11.7.2", "7.21.7")} does not allow a ToUnicode value of U+0000, U+FEFF or U+FFFE. "
                    + "Remove the character, or set Document.Conformance to None.");

            if (claim == PdfConformance.PdfA2a && IsPrivateUse(scalar) && !replaced && style.Replacement is null)
                throw new InvalidOperationException(
                    $"{site} holds U+{scalar:X4} at index {at.ToString(CultureInfo.InvariantCulture)} of its text in a style with a fallback chain, and the document claims {ClaimName(claim)}. "
                    + "ISO 19005-2:2011, 6.2.11.7.3 requires an ActualText entry for a character in the Private Use Area, and this text has none. "
                    + "Put it in a TextRun with ActualText set where the element takes runs (a run cell for a string cell, "
                    + "a zone for a running band). A plain string that no runs can replace, such as an index term, a "
                    + "bookmark title, a page label prefix or the text of a number label, takes none: leave the character "
                    + "out. Or set Document.Conformance to PdfA2u or None.");

            if (FontPieces.IsUncovered(style, scalar))
                throw new InvalidOperationException(
                    $"{site} holds U+{scalar:X4} at index {at.ToString(CultureInfo.InvariantCulture)} of its text, which no font of its chain has a glyph for ({FontsTried(style)}), and the document claims {ClaimName(claim)}. "
                    + $"{Clause(claim, "6.2.11.8", "7.21.8")} does not allow a reference to the .notdef glyph. "
                    + "Add a font that covers it to TextStyle.FallbackFonts, or set Document.Conformance to None.");
        }
    }

    /// <summary>The fonts a character was looked up in, in order, as a report names them.</summary>
    internal static string FontsTried(TextStyle style)
    {
        var text = new StringBuilder();
        var primary = style.FontRef;
        text.Append(primary.IsEmbedded
            ? $"{primary.Embedded.PostScriptName} ({primary.Embedded.ResourceName})"
            : new PdfFontResource(primary.Standard14, "F").BaseFontName);
        foreach (var handle in style.FallbackFontArray)
            text.Append(", ").Append(handle.PostScriptName).Append(" (").Append(handle.ResourceName).Append(')');
        return text.ToString();
    }
}
