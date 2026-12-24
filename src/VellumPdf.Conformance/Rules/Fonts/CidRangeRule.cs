// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Fonts;

/// <summary>
/// ISO 19005-2 §6.1.13 test 10. A conforming PDF/A-2 file shall not contain a CID value greater
/// than 65,535. This rule checks composite (Type 0) fonts that use an embedded CMap stream (not
/// Identity-H, Identity-V, or a predefined named CMap) by parsing the CMap's
/// <c>begincidrange</c> and <c>begincidchar</c> sections and looking up the CID produced for each
/// character code used in page content or in a normal annotation appearance. If any resolved CID exceeds 65,535, a finding is emitted
/// naming the offending CID value.
/// </summary>
/// <remarks>
/// Cites ISO 19005-2:2011, 6.1.13 and was cross-validated against veraPDF 1.30.2, which evaluates
/// this rule on the <c>CMapFile</c> object and gates it on the actual CIDs produced from text-show
/// operators (<c>Tj</c>, <c>TJ</c>, <c>'</c>, <c>"</c>) rendered through the Type 0 font — only
/// character codes actually used in content are checked, not the abstract maximum of all declared
/// cidrange entries. That scoping is veraPDF's. The 2026-11-21 audit against the clause text (#418)
/// found it narrower: 6.1.13 states the CID limit without it, and predefined named CMaps are not
/// checked.
/// <para>
/// <strong>Scope:</strong>
/// <list type="bullet">
///   <item>Identity-H / Identity-V: always conformant — a 2-byte character code can produce at
///   most CID 65535 by definition. These fonts are never checked.</item>
///   <item>Predefined named CMaps (e.g. <c>/UniGB-UCS2-H</c>): the character-collection table for
///   the predefined CMap is not embedded in this library, so the rule is deferred — no finding
///   is generated. This matches the §6.2.11.3.1-1 predefined-CMap deferral.</item>
///   <item>Embedded CMap streams: the CMap program is parsed for its <c>begincodespacerange</c>,
///   <c>begincidrange</c>, and <c>begincidchar</c> sections. Text-show operands are split into
///   character codes using the declared codespace (so codes are decoded the way veraPDF decodes
///   them, not by a fixed-width guess), and the CID resolved for each code is checked against the
///   65,535 limit.</item>
/// </list>
/// </para>
/// <para>
/// <strong>Defensive operation:</strong> on any CMap parse failure or lexer error the scan stops
/// and no finding is emitted; a malformed CMap never causes a spurious finding.
/// </para>
/// </remarks>
internal sealed class CidRangeRule : IConformanceRule
{
    public string RuleId => "ISO19005-2:6.1.13-10";

    public string Clause => "ISO 19005-2:2011, 6.1.13";

    private const int MaxCid = 65535;

    private static readonly PdfName _encoding = new("Encoding");
    private static readonly PdfName _descendantFonts = new("DescendantFonts");

    // The predefined CMaps listed in ISO 32000-1 Table 118. An /Encoding that names one of these
    // (excluding Identity-H/V, which are handled separately) is deferred — the character
    // collection table is not available in this library.
    // The predefined CMap names of ISO 32000-1 Table 118 — single shared copy (see PredefinedCMaps).
    private static readonly IReadOnlySet<string> _predefinedCMaps = PredefinedCMaps.Names;

    public void Evaluate(PreflightContext context)
    {
        // Keyed by the CMap stream's object number so each CMap is flagged at most once.
        var reported = new HashSet<int>();
        var cache = new Dictionary<object, EmbeddedCMapEntry?>(ReferenceEqualityComparer.Instance);

        foreach (var page in context.EnumeratePages())
        {
            if (context.ResolveInherited(page, PdfName.Resources) is not PdfDictionary resources)
                continue;
            if (context.Resolve(resources.Get(PdfName.Font)) is not PdfDictionary fonts || !fonts.Entries.Any())
                continue;

            Judge(fonts, ContentStreamUsage.Analyze(context, page));
        }

        context.ForEachAppearance(Judge);

        void Judge(PdfDictionary fonts, ContentUsage usage)
        {
            var embeddedCMaps = new Dictionary<string, EmbeddedCMapEntry>(StringComparer.Ordinal);
            foreach (var name in usage.UsedFonts)
            {
                // "/ 12 Tf" selects an empty name, which names no font.
                if (name.Length == 0)
                    continue;

                var entry = fonts.Get(new PdfName(name));
                if (entry is not null
                    && context.ForFont(cache, entry, () => TryGetEmbeddedCMap(context, entry)) is { } cmap)
                    embeddedCMaps[name] = cmap;
            }

            foreach (var show in usage.TextShows)
            {
                if (show.FontResourceName is { } name && embeddedCMaps.TryGetValue(name, out var cmap))
                    CheckCids(context, cmap, [show.Bytes], reported);
            }
        }
    }

    // Resolves a font dictionary reference to an EmbeddedCMapEntry descriptor when it is a Type0 font
    // with an embedded CMap stream (non-Identity, non-predefined-name /Encoding).
    private static EmbeddedCMapEntry? TryGetEmbeddedCMap(PreflightContext context, PdfObject? fontRef)
    {
        if (context.Resolve(fontRef) is not PdfDictionary font)
            return null;
        if (context.Resolve(font.Get(PdfName.Subtype)) is not PdfName { Value: "Type0" })
            return null;

        var rawEncoding = font.Get(_encoding);
        var encoding = context.Resolve(rawEncoding);

        // Identity-H / Identity-V: structurally bounded at 65535 — never fail.
        if (encoding is PdfName { Value: "Identity-H" or "Identity-V" })
            return null;

        // Any other predefined name: deferred (no character-collection table available).
        if (encoding is PdfName)
            return null;

        // /Encoding must be an indirect reference to a stream.
        if (rawEncoding is not PdfIndirectReference cmapRef)
            return null;
        if (context.ResolveStream(cmapRef) is not { } cmapStream)
            return null;
        if (context.DecodeStream(cmapStream) is not { } cmapBytes)
            return null;

        // Parse the CMap program to extract cidrange and cidchar mappings.
        var parsedCMap = EmbeddedCMapParser.Parse(cmapBytes);
        if (parsedCMap is null)
            return null; // malformed CMap — skip defensively

        return new EmbeddedCMapEntry(cmapRef.ObjectNumber, parsedCMap);
    }

    // Checks all CIDs produced from the pending strings against the 65,535 limit.
    private void CheckCids(
        PreflightContext context,
        EmbeddedCMapEntry current,
        List<byte[]> strings,
        HashSet<int> reported)
    {
        foreach (var bytes in strings)
        {
            // Split the string into the SAME character codes veraPDF decodes, using the CMap's
            // declared codespace — not a fixed-width guess. This is what keeps the rule
            // false-positive-safe: a code is only ever looked up if it is a valid codespace code,
            // so two single-byte codes are never accidentally combined into a spurious wide code
            // that happens to map past 65,535.
            foreach (var code in current.Cmap.DecodeCodes(bytes))
            {
                if (current.Cmap.TryLookupCid(code, out var cid)
                    && cid > MaxCid
                    && reported.Add(current.CmapObjectNumber))
                {
                    Report(context, cid);
                }
            }
        }
    }

    private void Report(PreflightContext context, int cid)
        => context.Report(
            RuleId,
            Clause,
            PreflightSeverity.Error,
            $"A CID value ({cid}) in an embedded CMap exceeds 65,535, which §6.1.13 prohibits.");

    // Associates a CMap stream object number with its parsed CMap content.
    private sealed class EmbeddedCMapEntry(int cmapObjectNumber, ParsedCMap cmap)
    {
        public int CmapObjectNumber { get; } = cmapObjectNumber;
        public ParsedCMap Cmap { get; } = cmap;
    }
}
