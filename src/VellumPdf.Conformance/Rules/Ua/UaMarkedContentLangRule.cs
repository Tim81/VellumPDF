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
/// <para>The places are asked in this order (ISO 32000-1, 14.9.2.3): the property lists from the
/// content outwards as far as the sequence with the MCID; the structure element and its
/// ancestors; the property lists round that sequence; the catalog. Only a language declares one
/// (14.9.2.2), and a null entry is no entry (7.3.9). An <c>/ActualText</c>, <c>/Alt</c> or
/// <c>/E</c> that begins with a language escape states its own language (14.9.2.1, 7.9.2.2),
/// and is not reported.</para>
///
/// <para>An entry that names no language, the empty string or a value that is no string, hides
/// the places further out on the catalog, on a structure element, and on a <c>/Span</c> without
/// an MCID, for content that no MCID nested in it takes over. It is passed over on any other
/// tag, which 14.9.2.1 gives no language to, and on a <c>/Span</c> with an MCID, where the clause
/// can be read both ways. A language is accepted on any tag.</para>
///
/// <para>veraPDF 1.30.4 takes an empty entry in the catalog or on a structure element for a
/// language, so this rule reports more. For an empty entry in a property list, what has been
/// measured is that veraPDF 1.30.4 reports 7.2-29.</para>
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

        bool Declared(LangState near, int? mcid, bool outerGiven, PdfDictionary page)
        {
            var state = near;
            if (state == LangState.Absent && mcid is int id)
                state = structTree.NearestLang(context, structTree.StructNodeForMcid(context, page, id));
            if (state != LangState.Absent)
                return state == LangState.Given;
            return outerGiven || catalog == LangState.Given;
        }

        foreach (var page in context.EnumeratePages())
        {
            var usage = ContentStreamUsage.Analyze(context, page);

            // ── 7.2-30/31/32: /Span BDC with ActualText/Alt/E and no lang ────
            foreach (var seq in usage.MarkedContentSequences)
            {
                if (!string.Equals(seq.Tag, "Span", StringComparison.Ordinal))
                    continue;

                // A string that begins with a language escape states its own language.
                var actualText = seq.Present.HasFlag(TextKeys.ActualText) && !seq.Escaped.HasFlag(TextKeys.ActualText);
                var alt = seq.Present.HasFlag(TextKeys.Alt) && !seq.Escaped.HasFlag(TextKeys.Alt);
                var expansion = seq.Present.HasFlag(TextKeys.E) && !seq.Escaped.HasFlag(TextKeys.E);
                if (!actualText && !alt && !expansion)
                    continue;
                if (Declared(seq.NearLang, seq.Mcid ?? seq.AncestorMcid, seq.OuterGiven, page))
                    continue;

                if (actualText)
                {
                    context.Report(
                        "ISO14289-1:7.2-30",
                        Clause,
                        PreflightSeverity.Error,
                        "A /Span-tagged marked-content sequence has an /ActualText property but no "
                        + "determinable natural language: the /Lang that counts for it, from its "
                        + "marked-content sequences, structure elements or the document catalog, "
                        + "names no language (it is empty or not a text string), or there is none. "
                        + "Give that entry a language or remove it; where there is none, give the "
                        + "sequence, the structure element or the catalog a /Lang "
                        + "(ISO 14289-1:2014, 7.2, testNumber 30).");
                }

                if (alt)
                {
                    context.Report(
                        "ISO14289-1:7.2-31",
                        Clause,
                        PreflightSeverity.Error,
                        "A /Span-tagged marked-content sequence has an /Alt property but no "
                        + "determinable natural language: the /Lang that counts for it, from its "
                        + "marked-content sequences, structure elements or the document catalog, "
                        + "names no language (it is empty or not a text string), or there is none. "
                        + "Give that entry a language or remove it; where there is none, give the "
                        + "sequence, the structure element or the catalog a /Lang "
                        + "(ISO 14289-1:2014, 7.2, testNumber 31).");
                }

                if (expansion)
                {
                    context.Report(
                        "ISO14289-1:7.2-32",
                        Clause,
                        PreflightSeverity.Error,
                        "A /Span-tagged marked-content sequence has an /E property but no "
                        + "determinable natural language: the /Lang that counts for it, from its "
                        + "marked-content sequences, structure elements or the document catalog, "
                        + "names no language (it is empty or not a text string), or there is none. "
                        + "Give that entry a language or remove it; where there is none, give the "
                        + "sequence, the structure element or the catalog a /Lang "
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
                    if (Declared(ctx.NearLang, ctx.Mcid, ctx.OuterGiven, page))
                        continue;

                    context.Report(
                        "ISO14289-1:7.2-34",
                        Clause,
                        PreflightSeverity.Error,
                        "A text-show operator (Tj/TJ/'/\") occurs with no determinable natural "
                        + "language: the /Lang that counts for it, from the marked-content "
                        + "sequences, structure elements or the document catalog, names no language "
                        + "(it is empty or not a text string), or there is none. Give that entry a "
                        + "language or remove it; where there is none, give the sequence, the "
                        + "structure element or the catalog a /Lang "
                        + "(ISO 14289-1:2014, 7.2, testNumber 34).");
                    firedTextNoLang = true;
                    break;
                }
            }
        }
    }
}
