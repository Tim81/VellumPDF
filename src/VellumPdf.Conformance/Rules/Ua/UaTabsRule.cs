// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;

namespace VellumPdf.Conformance.Rules.Ua;

/// <summary>
/// ISO 14289-1 §7.18.3 (Tab order). Every page that contains an annotation the clause applies to shall set its
/// <c>/Tabs</c> entry to <c>/S</c>, so that interactive elements are navigated in logical
/// structure order.
/// </summary>
/// <remarks>
/// Cites ISO 14289-1:2014, 7.18.3 and ISO 32000-1:2008, 7.7.3.3. It was written from veraPDF's
/// PDF/UA-1 profile and checked against veraPDF, before ISO 14289-1 was held. A page whose annotations are all exempt
/// under 7.18.1 is not asked for the entry (#956); veraPDF 1.30.4 asks it of such a page
/// (<c>docs/conformance-divergences.md</c>, D11). An <c>/Annots</c> entry that is not a dictionary cannot be shown exempt,
/// so it asks for <c>/Tabs</c>.
/// </remarks>
internal sealed class UaTabsRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.18.3-tabs";

    public string Clause => "ISO 14289-1:2014, 7.18.3";

    private static readonly PdfName _tabs = new("Tabs");

    public void Evaluate(PreflightContext context)
    {
        foreach (var page in context.EnumeratePages())
        {
            if (context.Resolve(page.Get(PdfName.Annots)) is not PdfArray annots || !AsksForTabs(context, annots, page))
                continue;

            // /Tabs is NOT an inheritable page attribute — ISO 32000-1 §7.7.3.4 / Table 31 lists only
            // Resources, MediaBox, CropBox and Rotate as inheritable. It must therefore be read from
            // the page object itself; a value set on an ancestor /Pages node does not satisfy it.
            if ((context.Resolve(page.Get(_tabs)) as PdfName)?.Value != "S")
            {
                context.Report(RuleId, Clause, PreflightSeverity.Error,
                    "A page containing annotations shall set its /Tabs entry to /S (structure order).");
            }
        }
    }

    private static bool AsksForTabs(PreflightContext context, PdfArray annots, PdfDictionary page)
    {
        for (var i = 0; i < annots.Count; i++)
        {
            if (context.Resolve(annots[i]) is not PdfDictionary annot || !UaAnnotationHelper.IsExempt(context, annot, page))
                return true;
        }

        return false;
    }
}
