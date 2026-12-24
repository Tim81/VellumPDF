// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Fonts;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.21.7 testNumber 2 (PDF/UA-1: forbidden ToUnicode values for shown glyphs).
/// For each glyph actually shown, its ToUnicode mapping shall not be U+0000, U+FEFF, or U+FFFE.
/// </summary>
/// <remarks>
/// The veraPDF predicate (object Glyph, clause 7.21.7, testNumber 2) is:
/// <c>toUnicode == null || (no U+0000, U+FEFF, U+FFFE in toUnicode)</c>. A null mapping (no
/// /ToUnicode stream, or the glyph's code is not mapped) is COMPLIANT — only an explicit bad value
/// fires this rule.
/// <para>
/// CRITICAL INVARIANT: only check codes that are ACTUALLY SHOWN in the document's content streams.
/// A /ToUnicode stream may contain bfchar/bfrange entries for codes that are never shown; veraPDF
/// does NOT flag those entries. Checking the whole CMap was the root cause of the previous false
/// positive that prompted the rule to be reverted (git ab5dc76). This implementation only evaluates
/// codes present in <see cref="TextShow.Bytes"/> records from <see cref="ContentStreamUsage"/>.
/// </para>
/// <para>
/// Scope: same as <see cref="UaNotdefGlyphRule"/> — composite (Type0) fonts with /Encoding =
/// /Identity-H or /Identity-V, descendant CIDFontType2, /CIDToGIDMap absent or /Identity.
/// Shown bytes are split as 2-byte big-endian codes. All rendering modes are checked (no Tr
/// exemption in the veraPDF predicate). Page content and normal annotation appearances are read.
/// </para>
/// <para>
/// A CMap that is not read in full is judged for the entries that were read. The CMap is read as
/// for ISO 19005-2, 6.2.11.7.2 (<see cref="ToUnicodeMap"/>), from the source codes of two bytes.
/// </para>
/// <para>
/// Cross-validated against veraPDF 1.30.2:
/// (a) ToUnicode maps a SHOWN code to U+0000 → veraPDF fires 7.21.7-2 (exit 1);
/// (b) ToUnicode maps a SHOWN code to a normal value → veraPDF does NOT fire 7.21.7-2 (exit 0);
/// (c) ToUnicode maps an UNUSED code to U+0000, only good codes shown → veraPDF does NOT fire
///     7.21.7-2 (exit 0) — the critical regression guard for the prior FP.
/// </para>
/// <para>Its behaviour was checked against veraPDF's PDF/UA-1 profile, and ISO 14289-1 was not
/// held when it was written. The 2026-11-21 audit against the clause text (#428) found it
/// narrower: only shown codes of Identity CIDFontType2 fonts are examined, where the text
/// speaks of all values in the ToUnicode CMap, and a simple font whose ToUnicode maps the shown
/// code to U+0000 passes here and fails veraPDF 1.30.4.</para>
/// <para>
/// A font shown only inside a form XObject is not examined, and veraPDF 1.30.2 and 1.30.4
/// refuse a violating one there on a hand-built file (#428).
/// </para>
/// </remarks>
internal sealed class UaToUnicodeForbiddenRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.21.7-2";

    public string Clause => "ISO 14289-1:2014, 7.21.7";

    private static readonly PdfName _descendantFonts = new("DescendantFonts");
    private static readonly PdfName _encoding = new("Encoding");
    private static readonly PdfName _cidToGidMap = new("CIDToGIDMap");
    private static readonly PdfName _toUnicode = new("ToUnicode");

    public void Evaluate(PreflightContext context)
    {
        var reported = false; // fire at most once per document

        var cache = new Dictionary<object, ToUnicodeMap?>(ReferenceEqualityComparer.Instance);

        foreach (var page in context.EnumeratePages())
        {
            if (reported) break;

            if (context.ResolveInherited(page, PdfName.Resources) is not PdfDictionary resources)
                continue;
            if (context.Resolve(resources.Get(PdfName.Font)) is not PdfDictionary fontResources)
                continue;

            Check(fontResources, ContentStreamUsage.Analyze(context, page));
        }

        context.ForEachAppearance(Check);

        void Check(PdfDictionary fontResources, ContentUsage usage)
        {
            if (reported)
                return;

            if (usage.TextShows.Count == 0)
                return;

            // Build map: resource name → parsed ToUnicode lookup (only for in-scope fonts that have
            // a /ToUnicode stream; skip fonts without /ToUnicode — null mapping is compliant).
            var codeToUnicode = new Dictionary<string, ToUnicodeMap>(StringComparer.Ordinal);
            foreach (var name in usage.UsedFonts)
            {
                if (name.Length == 0 || fontResources.Get(new PdfName(name)) is not { } value)
                    continue;
                if (context.ForFont(cache, value, () => ReadToUnicode(context, value)) is { } map)
                    codeToUnicode[name] = map;
            }
            if (codeToUnicode.Count == 0)
                return;

            // Check only the SHOWN codes.
            foreach (var show in usage.TextShows)
            {
                if (reported) break;
                if (show.FontResourceName is null)
                    continue;
                if (!codeToUnicode.TryGetValue(show.FontResourceName, out var map))
                    continue;

                var bytes = show.Bytes;
                for (var i = 0; i + 1 < bytes.Length; i += 2)
                {
                    var code = (bytes[i] << 8) | bytes[i + 1];
                    if (map.ForbiddenValue(code) is not { } uv)
                        continue; // not mapped, or an allowed value
                    context.Report(
                        RuleId,
                        Clause,
                        PreflightSeverity.Error,
                        $"A shown glyph (code 0x{code:X4}) in a composite font maps to a forbidden "
                        + $"Unicode value (U+{uv:X4}) in the /ToUnicode CMap. PDF/UA-1 §7.21.7 "
                        + "prohibits U+0000, U+FEFF, and U+FFFE as ToUnicode values for shown glyphs.");
                    reported = true;
                    break;
                }
            }
        }
    }

    // The ToUnicode map of an in-scope font, or null: a font out of scope, one without a ToUnicode
    // stream, or a stream that cannot be read.
    private static ToUnicodeMap? ReadToUnicode(PreflightContext context, PdfObject? fontRef)
    {
        if (!IsInScopeFont(context, fontRef, out var type0Font) || type0Font is null)
            return null;
        if (context.ResolveStream(type0Font.Get(_toUnicode)) is not { } stream
            || context.DecodeStream(stream) is not { } bytes)
            return null;
        return ToUnicodeMap.Parse(bytes, sourceDigits: 4);
    }

    // Returns true when fontRef resolves to an in-scope Type0 font (Identity-H/V + CIDFontType2 +
    // Identity/absent CIDToGIDMap). When true, type0Font is set to the resolved Type0 font dict
    // (for /ToUnicode lookup).
    private static bool IsInScopeFont(PreflightContext context, PdfObject? fontRef, out PdfDictionary? type0Font)
    {
        type0Font = null;
        if (context.Resolve(fontRef) is not PdfDictionary font)
            return false;
        if ((context.Resolve(font.Get(PdfName.Subtype)) as PdfName)?.Value != "Type0")
            return false;
        if ((context.Resolve(font.Get(_encoding)) as PdfName)?.Value is not ("Identity-H" or "Identity-V"))
            return false;
        if (context.Resolve(font.Get(_descendantFonts)) is not PdfArray descendants || descendants.Count == 0)
            return false;
        if (context.Resolve(descendants[0]) is not PdfDictionary cidFont)
            return false;
        if ((context.Resolve(cidFont.Get(PdfName.Subtype)) as PdfName)?.Value != "CIDFontType2")
            return false;

        // /CIDToGIDMap must be absent or the name /Identity.
        var cidToGidMapObj = context.Resolve(cidFont.Get(_cidToGidMap));
        if (cidToGidMapObj is not null
            && (cidToGidMapObj is not PdfName cidToGidMapName
                || cidToGidMapName.Value != "Identity"))
            return false;

        type0Font = font;
        return true;
    }
}
