// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;

namespace VellumPdf.Layout.Rendering;

/// <summary>
/// Selects a font and shows text for the three places that draw text: paragraphs (and the headings
/// and list text built on them), table cells and running bands. Each keeps its own text object,
/// colour and text matrix, and the order of them; only the font selection and the text operator are
/// shared, so a report made here covers every built-in element.
/// </summary>
internal static class TextEmitter
{
    /// <summary>
    /// Writes the <c>Tf</c> operator for <paramref name="style"/>, unless
    /// <paramref name="current"/> already holds the same font reference at the same size. The size
    /// is compared as the token the canvas writes, so two sizes that write the same number write
    /// one <c>Tf</c>, and a run in the same font at a size that writes another number writes a
    /// second. A caller that passes a fresh null writes a <c>Tf</c> every time.
    /// </summary>
    /// <remarks>
    /// Under a conformance claim, a named Standard 14 font that is selected is reported as
    /// <see cref="LayoutDiagnosticCode.UnembeddedFont"/>, once per <c>Tf</c> written. The report
    /// follows the write, so a size the canvas refuses reports nothing, and a value the enumeration
    /// does not name is never reported: reading its name is what makes the save throw, and the
    /// report would turn that exception into the strict refusal.
    /// </remarks>
    internal static void SelectFont(DrawContext ctx, PdfCanvas canvas, TextStyle style, ref SelectedFont? current) =>
        Select(ctx, canvas, style.FontRef, style.FontSize, ref current);

    /// <summary>
    /// <see cref="SelectFont(DrawContext, PdfCanvas, TextStyle, ref SelectedFont?)"/> for text that
    /// may hold characters of a fallback chain: selects the font of the text's first piece, so a
    /// text that starts in a fallback font is selected in it. A style with no chain selects what
    /// the overload without text selects.
    /// </summary>
    internal static void SelectFont(
        DrawContext ctx, PdfCanvas canvas, TextStyle style, string text, ref SelectedFont? current)
    {
        if (!style.HasChain)
        {
            SelectFont(ctx, canvas, style, ref current);
            return;
        }

        GuardStyle(ctx, style);
        Select(ctx, canvas, FontPieces.FirstFont(style, text), style.FontSize, ref current);
    }

    private static void Select(DrawContext ctx, PdfCanvas canvas, FontReference font, double size, ref SelectedFont? current)
    {
        // NaN and the infinities format without throwing and never equal a stored token, so the
        // canvas still refuses them.
        var sizeToken = PdfNumberFormat.FormatReal(size);
        if (current.HasValue
            && FontRefEqual(current.Value.Font, font)
            && current.Value.SizeToken == sizeToken)
            return;

        if (font.IsEmbedded)
        {
            var resourceName = ctx.UseEmbeddedFont(font.Embedded);
            canvas.SetFontByName(resourceName, size);
        }
        else
        {
            var fontResource = ctx.GetFont(font.Standard14);
            canvas.SetFont(fontResource, size);
            if (ctx.Diagnostics is { } sink && sink.Conformance != PdfConformance.None && Enum.IsDefined(font.Standard14))
                sink.Report(
                    LayoutDiagnosticCode.UnembeddedFont,
                    (long)font.Standard14,
                    static font => new PdfFontResource((Standard14)font, "F").BaseFontName
                        + " is a Standard 14 font and is not embedded. Give this element a style with an embedded"
                        + " font; SetDefaultFont applies only to Document.Add(string).",
                    perElement: true,
                    clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.UnembeddedFont, sink.Conformance));
        }
        current = new SelectedFont(font, sizeToken);
    }

    // The font-level refusals of a chain, once per style instance per save when the context has a
    // sink and every time when it has none. The walk before the layout makes the same checks for
    // the styles the elements hold, so this one reaches only what the walk could not read.
    private static void GuardStyle(DrawContext ctx, TextStyle style)
    {
        if (ctx.Diagnostics is { } sink && !sink.NoteChainChecked(style)) return;
        FallbackChecks.CheckStyle(style, ctx.OwningDocument, ctx.Conformance, DrawSite(ctx));
    }

    // A character no font of the chain covers is drawn as a substitute by the primary, which the
    // report of it then names along with the fonts that were tried.
    private static void NoteUncovered(LayoutDiagnosticSink sink, TextStyle style, string text, int start, int length)
    {
        var names = string.Join(
            ", ", style.FallbackFontArray.Select(h => $"{h.PostScriptName} ({h.ResourceName})"));
        var resource = style.FontRef.IsEmbedded ? style.FontRef.Embedded.ResourceName : string.Empty;
        for (var i = start; i < start + length;)
        {
            var scalar = char.IsHighSurrogate(text[i]) && i + 1 < start + length && char.IsLowSurrogate(text[i + 1])
                ? char.ConvertToUtf32(text[i], text[i + 1])
                : text[i];
            i += scalar > 0xFFFF ? 2 : 1;
            if (!char.IsSurrogate((char)Math.Min(scalar, 0xFFFF)) && FontPieces.IsUncovered(style, scalar))
                sink.NoteFontsTried(resource, scalar, names);
        }
    }

    private static FallbackSite DrawSite(DrawContext ctx)
    {
        if (ctx.Diagnostics is not { } sink) return "A text style";
        if (sink.CurrentRangeBand is { } rangeBand) return rangeBand;
        return new FallbackSite(new ElementSite(sink.CurrentKind, sink.CurrentIndex ?? 0));
    }

    /// <summary>
    /// Shows <paramref name="text"/> in the style's font: an embedded font as a glyph run that the
    /// canvas lists glyph 0 for, a Standard 14 font as a WinAnsi string.
    /// </summary>
    internal static void Show(PdfCanvas canvas, TextStyle style, string text)
    {
        if (style.FontRef.IsEmbedded)
            canvas.ShowEmbeddedText(style.FontRef.Embedded, text);
        else
            canvas.ShowText(text);
    }

    /// <summary>
    /// <see cref="Show(PdfCanvas, TextStyle, string)"/> for text that may hold characters of a
    /// fallback chain: each piece is shown in its own font, selected when it differs from
    /// <paramref name="current"/>, with no change of the text matrix between pieces. Under a
    /// claim, a piece is checked before it is written, so a refused character never reaches the
    /// canvas. A style with no chain shows what the overload without a context shows.
    /// With <paramref name="addedSpace"/> the last character is a space added after a word, which is
    /// shown in the word's last font when that font has it, in the same string as the word.
    /// In a PDF/A-2a file with <paramref name="origin"/>, a space inside the text that follows a word
    /// in a fallback font with a space glyph is shown in that word's string too, and the text
    /// matrix is then set where the text after the space starts, so nothing moves.
    /// </summary>
    internal static void Show(
        DrawContext ctx, PdfCanvas canvas, TextStyle style, string text, ref SelectedFont? current,
        bool addedSpace = false, LineOrigin? origin = null)
    {
        if (!style.HasChain)
        {
            ReportPrivateUse(ctx, style, text);
            Show(canvas, style, text);
            return;
        }

        GuardStyle(ctx, style);
        var claim = ctx.Conformance;
        var pieces = new FontPieces(style, text, addedSpace);
        // Set when the piece before has already written the first character of this one.
        var spaceTaken = false;
        // The text matrix was last set where the character at placedAt starts, at placedX.
        var placedAt = 0;
        var placedX = origin?.X ?? 0;
        while (pieces.MoveNext())
        {
            if (claim != PdfConformance.None)
                FallbackChecks.CheckText(style, text, pieces.Start, pieces.Length, FallbackTextRule.Drawn, claim, DrawSite(ctx));

            if (pieces.HasUncovered && ctx.Diagnostics is { } sink)
                NoteUncovered(sink, style, text, pieces.Start, pieces.Length);
            var start = pieces.Start;
            var length = pieces.Length;
            if (spaceTaken)
            {
                spaceTaken = false;
                start++;
                if (--length == 0) continue;
            }

            Select(ctx, canvas, pieces.Font, style.FontSize, ref current);
            var piece = start == 0 && length == text.Length ? text : text.Substring(start, length);

            // A piece that ends before a space is in another font than that space, or the space
            // would be part of it. Only a fallback font can be that piece: the primary takes every
            // space it covers.
            var end = start + length;
            spaceTaken = origin is not null && ctx.Tagged && ctx.Conformance == PdfConformance.PdfA2a
                && end < text.Length && text[end] == ' '
                && pieces.Font.IsEmbedded && pieces.Font.Embedded.Covers(' ');
            if (spaceTaken)
                piece += " ";

            if (pieces.Font.IsEmbedded)
                canvas.ShowEmbeddedText(pieces.Font.Embedded, piece);
            else
                canvas.ShowText(piece);

            // The text after the space starts where it was measured to start. It is measured from
            // the last placement, so a line is not measured again for each space that moves.
            if (spaceTaken && end + 1 < text.Length)
            {
                placedX += style.MeasureString(text[placedAt..(end + 1)]);
                placedAt = end + 1;
                canvas.SetTextMatrix(1, 0, 0, 1, placedX, origin!.Value.Y);
            }
        }
    }

    /// <summary>Where a string starts on the page.</summary>
    internal readonly record struct LineOrigin(double X, double Y);

    // ISO 19005-2:2011, 6.2.11.7.3: under level A a character of the Private Use Area needs an
    // ActualText entry. A chain refuses one before it is written (FallbackChecks), so this reads
    // only a style without a chain. A style with a replacement writes the entry. Every string
    // drawn comes through here, so nothing is allocated before a private-use character is found:
    // the lambda is in a method of its own.
    private static void ReportPrivateUse(DrawContext ctx, TextStyle style, string text)
    {
        if (ctx.Conformance != PdfConformance.PdfA2a || style.Replacement is not null
            || !style.FontRef.IsEmbedded || ctx.Diagnostics is not { } sink)
        {
            return;
        }

        // Every private-use character is a code unit of this range or a surrogate pair.
        var at = text.AsSpan().IndexOfAnyInRange('\uD800', '\uF8FF');
        if (at < 0) return;

        HashSet<int>? seen = null;
        for (var i = at; i < text.Length; i++)
        {
            var scalar = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])
                ? char.ConvertToUtf32(text[i], text[++i])
                : text[i];

            // A character the font lacks is drawn as glyph 0, whose ToUnicode value is U+FFFD,
            // so the clause does not reach it; NotdefGlyph reports it.
            if (!FallbackChecks.IsPrivateUse(scalar) || style.FontRef.Embedded.PeekGlyphId(scalar) == 0
                || !(seen ??= []).Add(scalar))
            {
                continue;
            }

            ReportPrivateUseCharacter(sink, scalar, text);
        }
    }

    private static void ReportPrivateUseCharacter(LayoutDiagnosticSink sink, int scalar, string text) =>
        sink.Report(
            LayoutDiagnosticCode.PrivateUseWithoutActualText,
            scalar,
            code => string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"U+{code:X4}, a character of the Private Use Area, is drawn with no ActualText in the text \"{Quoted(text)}\". The document claims PDF/A-2a, and ISO 19005-2:2011, 6.2.11.7.3 asks for an ActualText entry for such a character, so the file does not comply. Put it in a TextRun with ActualText set where the element takes runs (a run cell for a string cell, a zone for a running band). A plain string that no runs can replace, such as an index term, a bookmark title, a page label prefix or the text of a number label, takes none: leave the character out. Or claim PdfA2u or None. Version 3.0 will refuse this save."),
            perElement: true,
            clause: LayoutDiagnosticSink.ClauseFor(LayoutDiagnosticCode.PrivateUseWithoutActualText, sink.Conformance));

    // The text as a message quotes it: cut after 40 code units, never inside a surrogate pair.
    // Without the space a tagged line's last string ends in, which the caller did not write.
    private static string Quoted(string text)
    {
        text = text.TrimEnd(' ');
        if (text.Length <= 40) return text;
        var length = char.IsHighSurrogate(text[39]) ? 39 : 40;
        return string.Concat(text.AsSpan(0, length), "...");
    }

    /// <summary>
    /// The font in force in a text object: the reference, and the size as the token written for it.
    /// </summary>
    internal readonly record struct SelectedFont(FontReference Font, string SizeToken);

    private static bool FontRefEqual(FontReference a, FontReference b)
    {
        if (a.IsEmbedded != b.IsEmbedded) return false;
        return a.IsEmbedded
            ? ReferenceEquals(a.Embedded, b.Embedded)
            : a.Standard14 == b.Standard14;
    }
}
