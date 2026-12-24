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
/// (<c>docs/conformance-divergences.md</c>, D11). A null in <c>/Annots</c>, or a reference to nothing, is no annotation
/// (ISO 32000-1, 7.3.9 and 7.3.10). Any other entry that is no dictionary, or that cannot be parsed, cannot be shown exempt,
/// so it asks for <c>/Tabs</c>.
/// </remarks>
internal sealed class UaTabsRule : IConformanceRule
{
    public string RuleId => "ISO14289-1:7.18.3-tabs";

    public string Clause => "ISO 14289-1:2014, 7.18.3";

    private static readonly PdfName _tabs = new("Tabs");

    public void Evaluate(PreflightContext context)
    {
        var number = 0;
        foreach (var page in context.EnumeratePages())
        {
            number++;

            // Looked at without resolving: a page without annotations is passed over whatever its /Tabs holds.
            if (page.Get(PdfName.Annots) is null)
                continue;

            // /Tabs is NOT an inheritable page attribute — ISO 32000-1 §7.7.3.4 / Table 31 lists only
            // Resources, MediaBox, CropBox and Rotate as inheritable. It must therefore be read from
            // the page object itself; a value set on an ancestor /Pages node does not satisfy it.
            if ((context.Resolve(page.Get(_tabs)) as PdfName)?.Value == "S")
                continue;

            if (context.Resolve(page.Get(PdfName.Annots)) is not PdfArray annots || !AsksForTabs(context, annots, page))
                continue;

            context.Report(RuleId, Clause, PreflightSeverity.Error,
                $"Page {number} has an /Annots entry that is not shown to be exempt under ISO 14289-1, "
                + "7.18.1 (it exempts a hidden annotation, a Popup and one outside the crop box), and the page's /Tabs entry is not /S. PDF/UA-1 requires /Tabs /S "
                + "on such a page, so that the tab order follows the structure (ISO 14289-1:2014, 7.18.3). Set the page's "
                + "/Tabs entry to /S.");
        }
    }

    private static bool AsksForTabs(PreflightContext context, PdfArray annots, PdfDictionary page)
    {
        var cropBox = new UaAnnotationHelper.PageCropBox(context, page);
        for (var i = 0; i < annots.Count; i++)
        {
            try
            {
                var entry = context.Resolve(annots[i]);
                if (entry is null or PdfNull)
                    continue;
                if (entry is not PdfDictionary annot || !UaAnnotationHelper.IsExempt(context, annot, cropBox))
                    return true;
            }
            catch (InvalidDataException)
            {
                // What cannot be read cannot be shown exempt.
                return true;
            }
        }

        return false;
    }
}
