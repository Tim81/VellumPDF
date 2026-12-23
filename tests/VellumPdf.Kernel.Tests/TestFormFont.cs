// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Fonts.Standard14;

namespace VellumPdf.Kernel.Tests;

/// <summary>The form font the fixtures use: a field that shows text is saved under a claim with it alone (#671).</summary>
internal static class TestFormFont
{
    internal static readonly byte[] Bytes = Standard14Substitutes.GetFontProgram(Standard14.Helvetica);

    /// <summary>Gives a document that claims conformance the form font; one with no claim is left alone.</summary>
    internal static PdfDocument WhenClaimed(PdfDocument doc)
    {
        if (doc.Conformance != PdfConformance.None)
            doc.SetFormFont(Bytes);
        return doc;
    }
}
