// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Every canvas numbers its marked content from 0 (#974). A page drawn again on a new canvas therefore gets the
/// numbers its structure elements were registered with, which the PDF/A refusals that advise a new canvas rely on.
/// Numbers that ran on over the canvases of a page would leave those elements with no content.
/// </summary>
public sealed class McidRedrawTests
{
    private static int Draw(PdfDocument doc, PdfPage page, string text)
    {
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("P");
        canvas.BeginText().SetFont(doc.UseFont(Standard14.Helvetica), 12).SetTextMatrix(1, 0, 0, 1, 72, 720)
            .ShowText(text).EndText();
        canvas.EndMarkedContent();
        canvas.Finish();
        return mcid;
    }

    // A file with no claim is PDF 2.0 and one with a claim is PDF 1.7, and the message names the clause of its edition.
    [Theory]
    [InlineData(PdfConformance.None, "ISO 32000-2, 14.7.5.4")]
    [InlineData(PdfConformance.PdfA2b, "ISO 32000-1, 14.7.4.4")]
    public void Save_ElementsFromTwoCanvasesOfAPage_IsRefusedWithAWayOutThatTheCallerCanTake(
        PdfConformance claim, string clause)
    {
        using var doc = new PdfDocument { Conformance = claim, Tagged = true, Language = "en-US" };
        var page = doc.AddPage();
        foreach (var text in new[] { "first", "again" })
        {
            var element = new PdfStructElem("P");
            doc.RegisterStructElem(element);
            element.AddMarkedContent(page, Draw(doc, page, text));
        }

        var refusal = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "The P structure element claims MCID 0 on a page that the P structure element claims it on too. "
            + "A marked-content sequence has one parent element, and the parent tree names one (" + clause + "). Draw all the "
            + "marked content of the page on one canvas, or register elements only with the numbers of the canvas finished last. Nothing was "
            + "written, and the document is unchanged. No member removes a kid from an element or an element from the "
            + "document, so build a new document.",
            refusal.Message);
    }

    [Fact]
    public void BeginMarkedContent_PageDrawnAgain_GivesTheNumberTheElementAlreadyHolds()
    {
        using var doc = new PdfDocument { Tagged = true, Language = "en-US" };
        var page = doc.AddPage();
        var element = new PdfStructElem("P");
        doc.RegisterStructElem(element);
        var first = Draw(doc, page, "first");
        element.AddMarkedContent(page, first);

        var again = Draw(doc, page, "again");

        Assert.Equal(0, first);
        Assert.Equal(0, again);
        using var pdf = new Pdf(Save(doc));
        var structure = ReadStructure(pdf);
        var written = Assert.Single(structure.OfType("P"));
        Assert.Equal([0], written.Mcids);
        var sequence = Assert.Single(ScanPages(pdf).Sequences);
        Assert.Equal(0, sequence.Mcid);
        Assert.Contains("(again) Tj", pdf.Page(0), StringComparison.Ordinal);
        Assert.DoesNotContain("(first)", pdf.Page(0), StringComparison.Ordinal);
        var entry = Assert.Single(ReadParentTree(pdf, structure).Values);
        Assert.Equal(written.Object, Assert.IsType<VellumPdf.Core.PdfIndirectReference>(Assert.Single(entry)).ObjectNumber);
    }
}
