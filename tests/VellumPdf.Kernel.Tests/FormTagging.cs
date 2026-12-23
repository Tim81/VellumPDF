// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>What a fixture with form fields needs before PDF/UA-1 lets it be saved (#777).</summary>
internal static class FormTagging
{
    /// <summary>
    /// Under PDF/UA-1, registers for each widget a <c>Form</c> element that references it and has its name as
    /// <c>AltText</c>. Under every other claim the document is left as it is.
    /// </summary>
    internal static PdfDocument ForUa1(PdfDocument doc, params (string Name, string? Export)[] widgets)
    {
        if (doc.Conformance != PdfConformance.PdfUA1)
            return doc;

        foreach (var (name, export) in widgets)
        {
            var form = new PdfStructElem("Form") { AltText = name };
            if (export is null)
                form.AddFormFieldReference(name);
            else
                form.AddFormFieldReference(name, export);
            doc.RegisterStructElem(form);
        }

        return doc;
    }
}
