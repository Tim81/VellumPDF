// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Metadata;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.2 natural-language determination rules (B8 batch):
/// <list type="bullet">
///   <item>7.2-2 (PDOutline): the document outline must have a determinable natural language —
///         satisfied by the catalog <c>/Lang</c>, or by a language escape in every title. Fires
///         when the catalog has an <c>/Outlines</c> entry with at least one outline item, the
///         catalog declares no language and a title has no escape.</item>
///   <item>7.2-33 (XMPLangAlt): a metadata language-alternative array that carries an
///         <c>x-default</c> item must have a determinable language — satisfied by the
///         catalog <c>/Lang</c>. Fires when the catalog XMP contains any <c>rdf:Alt</c> with
///         an <c>x-default</c> item AND the catalog declares no language.</item>
/// </list>
/// </summary>
/// <remarks>
/// <para><strong>gContainsCatalogLang short-circuit (the dominant path).</strong>
/// UaLangRule requires a non-empty catalog <c>/Lang</c>, which ISO 14289-1 §7.2 does not require
/// when the language is declared another way. A file that passes UaLangRule therefore has a catalog
/// <c>/Lang</c>, which satisfies BOTH rules unconditionally (<c>gContainsCatalogLang == true</c>).
/// These rules can only fire in a document that already fails 7.2-lang. When the catalog carries a
/// non-empty <c>/Lang</c>, this rule emits nothing and returns immediately.</para>
///
/// <para><strong>An empty catalog <c>/Lang</c> does not end this rule.</strong> ISO 32000-1,
/// 14.9.2.2 reads the empty string as an unknown language. veraPDF 1.30.4 takes the entry as a
/// language and reports no 7.2-33.</para>
///
/// <para><strong>Clause semantics confirmed by veraPDF 1.30.2 probing:</strong></para>
/// <list type="bullet">
///   <item>7.2-2: fires only when the catalog has an <c>/Outlines</c> dict with at least one
///     outline item (<c>/First</c> present) AND the catalog has no <c>/Lang</c>. A document
///     without any <c>/Outlines</c> entry does NOT trigger 7.2-2 even when the catalog has no
///     <c>/Lang</c> — confirmed empirically.</item>
///   <item>7.2-33: fires when the catalog XMP contains any <c>rdf:Alt</c> language-alternative
///     array whose items include an <c>xml:lang="x-default"</c> entry AND the catalog has no
///     <c>/Lang</c>. Verified: the check applies to ANY lang-alt with x-default (dc:title,
///     dc:description, etc.) — not limited to dc:title. A lang-alt without x-default does NOT
///     trigger the rule. No XMP at all does NOT trigger the rule.</item>
/// </list>
///
/// <para>Cites ISO 14289-1:2014 §7.2 and was empirically validated against veraPDF 1.30.2. It was
/// written from veraPDF's PDF/UA-1 profile and checked against veraPDF, before ISO 14289-1 was
/// held. The 2026-11-21 audit against the clause text (#428) found it slightly broader: of the
/// places a <c>/Lang</c> can stand, only the catalog is accepted.</para>
///
/// <para><strong>A language escape.</strong> 7.2-2 is not reported when every outline title begins
/// with one (ISO 32000-1, 14.9.2.1 and 7.9.2.2). By its profile, veraPDF 1.30.4 does not read
/// it.</para>
/// </remarks>
internal sealed class UaOutlineLangRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.2-2-33";

    public string Clause => "ISO 14289-1:2014, 7.2";

    private static readonly PdfName _outlines = new("Outlines");
    private static readonly PdfName _first = new("First");
    private static readonly PdfName _next = new("Next");
    private static readonly PdfName _title = new("Title");
    private static readonly PdfName _metadata = new("Metadata");

    public void Evaluate(PreflightContext context)
    {
        // A catalog language settles both checks; an empty one, or null, is none.
        if (NaturalLanguage.Of(context, context.Catalog) == LangState.Given)
            return;

        // ── 7.2-2: document outline requires determinable language ─────────────
        // Fire when the catalog has an /Outlines entry whose dict has a /First
        // child (i.e. the outline is non-empty), the catalog has no /Lang and a title has no
        // language escape.
        Check72_2(context);

        // ── 7.2-33: XMP lang-alt x-default requires determinable language ─────
        // Fire when the catalog XMP contains any rdf:Alt with an x-default
        // xml:lang item AND the catalog has no /Lang.
        Check72_33(context);
    }

    private void Check72_2(PreflightContext context)
    {
        if (context.Resolve(context.Catalog.Get(_outlines)) is not PdfDictionary outlines)
            return; // no outline tree — rule does not apply

        // An outline dict without /First has no items — do not fire.
        if (outlines.Get(_first) is null || EveryTitleStatesItsLanguage(context, outlines))
            return;

        context.Report(
            "ISO14289-1:7.2-2",
            Clause,
            PreflightSeverity.Error,
            "The document outline (catalog /Outlines) requires a determinable natural language, "
            + "but the document catalog declares no language and an item's title does not begin "
            + "with a language escape (ISO 14289-1:2014, 7.2, testNumber 2).");
    }

    // Whether there are items and each title begins with a language escape. An item is read once.
    private static bool EveryTitleStatesItsLanguage(PreflightContext context, PdfDictionary outlines)
    {
        // An object is a number and a generation.
        var visited = new HashSet<(int, int)>();
        var pending = new Stack<PdfObject?>();
        pending.Push(outlines.Get(_first));
        var any = false;
        while (pending.TryPop(out var next))
        {
            if (next is PdfIndirectReference r && !visited.Add((r.ObjectNumber, r.Generation)))
                continue;
            var value = context.Resolve(next);
            if (value is null or PdfNull)
                continue;
            if (value is not PdfDictionary item)
                return false;
            if (!TextEntry.StartsWithLanguageEscape(context, item, _title))
                return false;

            any = true;
            pending.Push(item.Get(_next));
            pending.Push(item.Get(_first));
        }

        return any;
    }

    private void Check72_33(PreflightContext context)
    {
        var stream = context.ResolveStream(context.Catalog.Get(_metadata));
        if (stream is null)
            return; // no metadata — 7.2-33 does not fire (no lang-alt to check)

        var bytes = context.DecodeStream(stream);
        if (bytes is null)
            return;

        var xmp = XmpReader.Parse(bytes);
        if (xmp is null)
            return; // malformed XMP — already caught by UaMetadataRule

        if (!XmpReader.HasXDefaultLangAlt(xmp))
            return; // no lang-alt with x-default item — rule does not apply

        context.Report(
            "ISO14289-1:7.2-33",
            Clause,
            PreflightSeverity.Error,
            "The catalog XMP metadata contains a language-alternative array (rdf:Alt) with an "
            + "x-default item, which requires a determinable natural language, but the document "
            + "catalog declares no language (ISO 14289-1:2014, 7.2, testNumber 33).");
    }
}
