// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Conformance.Rules.Structure;
using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.2 natural-language determination rules (Batch C1):
/// <list type="bullet">
///   <item>7.2-30 (SEMarkedContent): a <c>/Span</c>-tagged BDC with <c>/ActualText</c> must have a
///         determinable language.</item>
///   <item>7.2-31 (SEMarkedContent): a <c>/Span</c>-tagged BDC with <c>/Alt</c> must have a
///         determinable language.</item>
///   <item>7.2-32 (SEMarkedContent): a <c>/Span</c>-tagged BDC with <c>/E</c> must have a
///         determinable language.</item>
///   <item>7.2-34 (SETextItem): each text-show operator must have a determinable language.</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>The innermost <c>/Lang</c> entry decides, and only one with text declares a language
/// (ISO 32000-1, 14.9.2.2 and 14.9.2.3). The places are asked in this order: the property lists
/// from the content outwards as far as the sequence with the MCID; the structure element and its
/// ancestors; the property lists round that sequence; the catalog. A null entry is no entry
/// (7.3.9). veraPDF takes an empty entry for a language, so this rule reports more.</para>
///
/// <para><strong>Scope:</strong> page content streams only. Form XObjects, Type 3 CharProcs,
/// and annotation appearance streams are not walked.</para>
///
/// <para>Cites ISO 14289-1:2014, 7.2. It was written from veraPDF's PDF/UA-1 profile and checked
/// against veraPDF, before ISO 14289-1 was held. The 2026-11-21 audit against the clause text
/// (#428) found the scope narrower: only page content streams are walked.</para>
/// </remarks>
internal sealed class UaMarkedContentLangRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.2-30-31-32-34";

    public string Clause => "ISO 14289-1:2014, 7.2";

    public void Evaluate(PreflightContext context)
    {
        var catalog = NaturalLanguage.Of(context, context.Catalog);
        var structTree = StructureTree.Analyze(context);
        var firedTextNoLang = false;

        bool Declared(LangState near, int? mcid, LangState outer, PdfDictionary page)
        {
            var state = near;
            if (state == LangState.Absent && mcid is int id)
                state = structTree.NearestLang(context, structTree.StructNodeForMcid(context, page, id));
            if (state == LangState.Absent)
                state = outer;
            if (state == LangState.Absent)
                state = catalog;
            return state == LangState.Given;
        }

        foreach (var page in context.EnumeratePages())
        {
            var usage = ContentStreamUsage.Analyze(context, page);

            // ── 7.2-30/31/32: /Span BDC with ActualText/Alt/E and no lang ────
            foreach (var seq in usage.MarkedContentSequences)
            {
                if (!string.Equals(seq.Tag, "Span", StringComparison.Ordinal))
                    continue;

                if (seq.ActualText is null && seq.Alt is null && seq.Expansion is null)
                    continue;
                if (Declared(seq.NearLang, seq.Mcid ?? seq.AncestorMcid, seq.OuterLang, page))
                    continue;

                if (seq.ActualText is not null)
                {
                    context.Report(
                        "ISO14289-1:7.2-30",
                        Clause,
                        PreflightSeverity.Error,
                        "A /Span-tagged marked-content sequence has an /ActualText property but no "
                        + "determinable natural language: the innermost /Lang among its "
                        + "marked-content sequences, its structure elements and the document "
                        + "catalog is empty, or there is none "
                        + "(ISO 14289-1:2014, 7.2, testNumber 30).");
                }

                if (seq.Alt is not null)
                {
                    context.Report(
                        "ISO14289-1:7.2-31",
                        Clause,
                        PreflightSeverity.Error,
                        "A /Span-tagged marked-content sequence has an /Alt property but no "
                        + "determinable natural language: the innermost /Lang among its "
                        + "marked-content sequences, its structure elements and the document "
                        + "catalog is empty, or there is none "
                        + "(ISO 14289-1:2014, 7.2, testNumber 31).");
                }

                if (seq.Expansion is not null)
                {
                    context.Report(
                        "ISO14289-1:7.2-32",
                        Clause,
                        PreflightSeverity.Error,
                        "A /Span-tagged marked-content sequence has an /E property but no "
                        + "determinable natural language: the innermost /Lang among its "
                        + "marked-content sequences, its structure elements and the document "
                        + "catalog is empty, or there is none "
                        + "(ISO 14289-1:2014, 7.2, testNumber 32).");
                }
            }

            // ── 7.2-34: text show with no determinable language ───────────────
            // Fire at most once per page to avoid flooding; the per-show FP risk is the same for
            // every show on the same page.
            if (!firedTextNoLang)
            {
                foreach (var ctx in usage.TextShowContexts)
                {
                    if (Declared(ctx.NearLang, ctx.Mcid, ctx.OuterLang, page))
                        continue;

                    context.Report(
                        "ISO14289-1:7.2-34",
                        Clause,
                        PreflightSeverity.Error,
                        "A text-show operator (Tj/TJ/'/\") occurs with no determinable natural "
                        + "language: the innermost /Lang among the marked-content sequences, the "
                        + "structure elements and the document catalog is empty, or there is none "
                        + "(ISO 14289-1:2014, 7.2, testNumber 34).");
                    firedTextNoLang = true;
                    break;
                }
            }
        }
    }
}
