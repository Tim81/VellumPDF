// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using VellumPdf.Conformance.Rules.Fonts;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.21.7 testNumber 1 (PDF/UA-1): for every character code actually used to render
/// text, the font shall define a mapping from that code to a Unicode value. This does NOT require a
/// <c>/ToUnicode</c> stream in every case — the Unicode value is a <em>derived</em> property. For a
/// standard-encoded simple font the value is derived from the code's glyph name (via the font
/// <c>/Encoding</c>) resolved through the Adobe Glyph List, so no <c>/ToUnicode</c> is needed.
/// </summary>
/// <remarks>
/// <para>
/// The veraPDF predicate (object Glyph, clause 7.21.7, testNumber 1) is
/// <c>toUnicode != null</c> where <c>toUnicode</c> is a <em>computed</em> attribute: veraPDF first
/// tries the font's <c>/ToUnicode</c> CMap for the code; failing that, for a simple font it resolves
/// the code's glyph name (base encoding + <c>/Differences</c>) and looks it up in the Adobe Glyph
/// List (including the algorithmic <c>uniXXXX</c> / <c>uXXXXXX</c> forms). A naive
/// <c>/ToUnicode != null</c> check therefore over-rejects perfectly conformant WinAnsi/MacRoman
/// simple fonts. This rule models the derivation so it only fires when a used code has NO Unicode
/// value by ANY route.
/// </para>
/// <para>
/// A used code's Unicode value is considered "available" when ANY of the following holds:
/// <list type="number">
///   <item>the font's <c>/ToUnicode</c> CMap maps that code, OR</item>
///   <item>(simple fonts) the code resolves through the font <c>/Encoding</c> (a base encoding name
///   plus any <c>/Differences</c>) to a glyph name that the Adobe Glyph List resolves to a Unicode
///   scalar — this also covers the algorithmic <c>uniXXXX</c> / <c>uXXXXXX</c> glyph-name forms via
///   <see cref="AdobeGlyphList.TryGetCodepoint"/>.</item>
/// </list>
/// The rule fires §7.21.7-1 only when a used code has none of these (e.g. a simple font whose
/// <c>/Differences</c> maps a shown code to a custom name such as <c>g17</c> that is not in the AGL,
/// and there is no <c>/ToUnicode</c> stream).
/// </para>
/// <para>
/// Scope is deliberately narrow to stay false-positive-safe:
/// <list type="bullet">
///   <item>Only simple fonts (<c>/Subtype /Type1</c> or <c>/Subtype /TrueType</c>) actually selected
///   by a <c>Tf</c> operator and used to show text are evaluated. Composite (Type0) fonts are
///   SKIPPED — veraPDF derives their Unicode from the CID system / embedded CMap, which is not
///   modelled here; under-detecting is preferred over a false positive.</item>
///   <item>A simple font with NO <c>/Encoding</c> entry is skipped: its built-in program encoding may
///   still let veraPDF derive Unicode, which cannot be reproduced confidently here. ZapfDingbats with
///   no font descriptor is the exception, as its built-in glyph names are known.</item>
///   <item>Page content and the normal appearance stream of each annotation are read, hidden
///   annotations included. An appearance with no <c>/Font</c> resources of its own, or one that is
///   damaged, is skipped.</item>
///   <item>A used code whose encoding leaves the glyph-name slot undefined (null) or maps it to
///   <c>.notdef</c> is skipped (no confident glyph name → cannot positively conclude "no Unicode").</item>
///   <item>On a decode failure the code is skipped (no finding). A code without an entry is skipped
///   too where the <c>/ToUnicode</c> CMap is not read in full or is based on another.</item>
/// </list>
/// Fires at most once per document.
/// </para>
/// <para>Its behaviour was checked against veraPDF's PDF/UA-1 profile, and ISO 14289-1 was not
/// held when it was written. The 2026-11-21 audit against the clause text (#428) found it
/// narrower: only Type 1 and TrueType fonts with an <c>/Encoding</c> are examined (and, since
/// #882, ZapfDingbats with no font descriptor), and it
/// models veraPDF's derived-Unicode approach, not the four exemptions the text lists.</para>
/// <para>
/// A font shown only inside a form XObject is not examined, and veraPDF 1.30.2 and 1.30.4
/// refuse a violating one there on a hand-built file (#428).
/// </para>
/// </remarks>
internal sealed class UaToUnicodeCharMappingRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.21.7-1";

    public string Clause => "ISO 14289-1:2014, 7.21.7";

    private static readonly PdfName _encoding = new("Encoding");
    private static readonly PdfName _toUnicode = new("ToUnicode");

    public void Evaluate(PreflightContext context)
    {
        var reported = false;
        var pagesDone = false; // page content has given its finding
        ExceptionDispatchInfo? damaged = null;
        var appearancesRead = new HashSet<object>();
        var models = new Dictionary<object, (SimpleFontModel? Model, ExceptionDispatchInfo? Damaged)>();
        var pageNumber = 0;

        foreach (var page in context.EnumeratePages())
        {
            pageNumber++;

            if (context.ResolveInherited(page, PdfName.Resources) is PdfDictionary resources
                && context.Resolve(resources.Get(PdfName.Font)) is PdfDictionary pageFonts)
            {
                pagesDone = Check(context, pageFonts, ContentStreamUsage.Analyze(context, page), models,
                    appearancePage: null, report: !reported, ref damaged);
                reported |= pagesDone;
            }

            // An appearance finding does not end the walk: page content is read until it has a
            // finding of its own, so that a failure there is still met.
            if (pagesDone)
                break;

            if (reported)
                continue;

            foreach (var (fonts, usage) in ContentStreamUsage.AnalyzeAppearances(context, page, appearancesRead))
            {
                reported = Check(context, fonts, usage, models, pageNumber, report: true, ref damaged);
                if (reported) break;
            }
        }

        // A /ToUnicode map of page content that does not decode fails the rule, after the rest was read.
        damaged?.Throw();
    }

    // True when a code shown by one content stream has no Unicode value. It is reported when asked.
    private bool Check(
        PreflightContext context, PdfDictionary fontResources, ContentUsage usage,
        Dictionary<object, (SimpleFontModel? Model, ExceptionDispatchInfo? Damaged)> models,
        int? appearancePage, bool report, ref ExceptionDispatchInfo? damaged)
    {
        if (usage.TextShows.Count == 0)
            return false;

        // Build, for each in-scope simple font actually used in this stream, the data needed to
        // decide per code whether a Unicode value is available.
        var byName = new Dictionary<string, SimpleFontModel>(StringComparer.Ordinal);
        foreach (var entry in fontResources.Entries)
        {
            var name = entry.Key.Value;
            if (!usage.UsedFonts.Contains(name))
                continue;
            try
            {
                if (context.Resolve(entry.Value) is not PdfDictionary font)
                    continue;
                var key = ContentStreamUsage.FontKey(entry.Value, font);
                if (!models.TryGetValue(key, out var built))
                    models[key] = built = TryBuildModel(context, font);
                if (appearancePage is null)
                    damaged ??= built.Damaged;
                if (built.Model is not null)
                    byName[name] = built.Model;
            }
            catch (Exception e) when (appearancePage is not null && e is not OutOfMemoryException)
            {
                // A damaged font object in an appearance is skipped.
            }
        }
        if (byName.Count == 0)
            return false;

        foreach (var show in usage.TextShows)
        {
            if (show.FontResourceName is null)
                continue;
            if (!byName.TryGetValue(show.FontResourceName, out var model))
                continue;

            foreach (var b in show.Bytes)
            {
                var code = b; // simple font: one byte == one character code
                if (model.HasUnicode(code))
                    continue;
                if (!model.CanConcludeMissing(code))
                    continue; // no confident glyph name for this code → skip (FP-safe)

                if (!report)
                    return true;

                var where = appearancePage is null
                    ? ""
                    : $" in the appearance of an annotation on page {appearancePage}";
                var fix = appearancePage is null
                    ? ""
                    : " Add a /ToUnicode entry for the code to that font, or remove the PDF/UA-1 claim.";
                context.Report(
                    RuleId,
                    Clause,
                    PreflightSeverity.Error,
                    $"A character code (0x{code:X2}) used to render text with a simple font{where} has no "
                    + "Unicode value: its glyph name is not in the Adobe Glyph List and the font has "
                    + "no /ToUnicode entry that maps the code. PDF/UA-1 §7.21.7 requires every used "
                    + "character code to map to a Unicode value." + fix);
                return true;
            }
        }
        return false;
    }

    // Builds a model for an in-scope simple font, or null when the font is out of scope / not
    // confidently analysable (composite font, no /Encoding, unreadable ToUnicode structure, …).
    private static (SimpleFontModel? Model, ExceptionDispatchInfo? Damaged) TryBuildModel(
        PreflightContext context, PdfDictionary font)
    {
        // Simple fonts only. Type0 (composite) is skipped — Unicode derivation for CIDs is not modelled.
        var subtype = (context.Resolve(font.Get(PdfName.Subtype)) as PdfName)?.Value;
        if (subtype is not ("Type1" or "TrueType"))
            return default;

        // Resolve the /Encoding to a 256-slot glyph-name map. No /Encoding (or an unresolvable one)
        // → skip: the program's built-in encoding may still yield Unicode via veraPDF, unmodelled here.
        var glyphNames = SimpleFontEncoding.Resolve(context, context.Resolve(font.Get(_encoding)))
            ?? SimpleFontEncoding.BuiltInZapfDingbats(context, font);
        if (glyphNames is null)
            return default;

        // Parse the /ToUnicode CMap if present (only the set of mapped codes is needed here).
        ToUnicodeMap? mapped = null;
        if (context.ToUnicodeOf(font.Get(_toUnicode)) is { } read)
        {
            // A map that does not decode may hold any code, so the font is not judged.
            if (read.Damaged is not null)
                return (null, read.Damaged);
            mapped = read.Map;
        }

        return (new SimpleFontModel(glyphNames, mapped), null);
    }

    // Per-font decision model for one simple font.
    private sealed class SimpleFontModel(string?[] glyphNames, ToUnicodeMap? toUnicodeMap)
    {
        private readonly string?[] _glyphNames = glyphNames;
        private readonly ToUnicodeMap? _toUnicodeMap = toUnicodeMap;

        // True when a Unicode value is available for the code by ToUnicode or by AGL glyph-name resolution.
        public bool HasUnicode(int code)
        {
            if (_toUnicodeMap is not null && _toUnicodeMap.Maps(ToUnicodeMap.Key(1, code)))
                return true;

            var glyphName = code >= 0 && code < _glyphNames.Length ? _glyphNames[code] : null;
            if (glyphName is null)
                return false;
            return AdobeGlyphList.TryGetCodepoint(glyphName, out _);
        }

        // True only when we have a confident glyph name for the code that is NOT AGL-resolvable — the
        // only situation in which "no Unicode value" can be positively concluded. When the code has no
        // glyph name (null slot) or maps to .notdef we cannot conclude a violation (FP-safe skip).
        // A map that is not read in full, one based on another included, may hold the code.
        public bool CanConcludeMissing(int code)
        {
            if (_toUnicodeMap is { ReadInFull: false })
                return false;

            var glyphName = code >= 0 && code < _glyphNames.Length ? _glyphNames[code] : null;
            return glyphName is not null && glyphName != ".notdef";
        }
    }
}
