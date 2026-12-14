// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Annotations;
using VellumPdf.Canvas;
using VellumPdf.Document;
using KernelConformance = VellumPdf.Document.PdfConformance;

namespace VellumPdf.Conformance.Tests;

/// <summary>
/// <see cref="PdfPreflight"/> reads the structure kids that <c>PdfStructElem.AddMarkedContent</c>,
/// <c>AddLinkReference</c> and <c>AddFormFieldReference</c> write (#604, #569): a marked-content
/// reference to another page, an object reference to an annotation, and an integer beside them in
/// one <c>/K</c>. Each test first asserts that the saved file holds the kids, so the verdict is about
/// the new construct and not about a file that dodged it.
/// </summary>
public sealed class StructureKidPreflightTests
{
    private static readonly DateTimeOffset Pinned = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);

    private static PdfDocument NewDocument(KernelConformance claim)
    {
        var d = new PdfDocument
        {
            Conformance = claim,
            Timestamp = Pinned,
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            Language = "en-US",
        };
        d.Info.Title = "Preflight kids";
        return d;
    }

    private static byte[] Save(PdfDocument d)
    {
        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    private static string Text(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    // P > [MCID, Link > [MCID, OBJR], MCID] on one page.
    private static byte[] MixedKidsFile(KernelConformance claim)
    {
        var d = NewDocument(claim);
        var page = d.AddPage();
        var link = new PdfLinkAnnotation { Rect = new PdfRectangle(72, 700, 272, 720), Uri = "https://example.com/", Contents = "Example site" };
        d.RegisterLinkAnnotation(page, link);
        var canvas = new PdfCanvas(page);
        var a = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        var b = canvas.BeginMarkedContent("Link");
        canvas.EndMarkedContent();
        var c = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        canvas.Finish();
        var para = new PdfStructElem("P");
        var linkElem = new PdfStructElem("Link");
        para.AddMarkedContent(page, a);
        para.AddChild(linkElem);
        linkElem.AddMarkedContent(page, b).AddLinkReference(page, link);
        para.AddMarkedContent(page, c);
        d.RegisterStructElem(para);
        return Save(d);
    }

    // One P with marked content on two pages: an integer for its own page and an MCR for the other.
    private static byte[] TwoPagesFile(KernelConformance claim)
    {
        var d = NewDocument(claim);
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var first = new PdfCanvas(p1);
        var a = first.BeginMarkedContent("P");
        first.EndMarkedContent();
        first.Finish();
        var second = new PdfCanvas(p2);
        var b = second.BeginMarkedContent("P");
        second.EndMarkedContent();
        second.Finish();
        var para = new PdfStructElem("P") { Page = p1 };
        para.AddMarkedContent(p1, a).AddMarkedContent(p2, b);
        d.RegisterStructElem(para);
        return Save(d);
    }

    private static byte[] LinkFile()
    {
        var d = NewDocument(KernelConformance.PdfUA1);
        var page = d.AddPage();
        var link = new PdfLinkAnnotation { Rect = new PdfRectangle(72, 700, 272, 720), Uri = "https://example.com/", Contents = "Example site" };
        d.RegisterLinkAnnotation(page, link);
        var linkElem = new PdfStructElem("Link");
        linkElem.AddLinkReference(page, link);
        d.RegisterStructElem(linkElem);
        return Save(d);
    }

    private static string Describe(PreflightResult result) =>
        string.Join("; ", result.Assertions.Select(a => $"{a.Severity} {a.RuleId}"));

    [Fact]
    public void AMixedKidFile_isCompliantUnderPdfA2aAndUA1()
    {
        foreach (var (claim, level) in new[]
        {
            (KernelConformance.PdfA2a, PdfConformance.PdfA2A),
            (KernelConformance.PdfUA1, PdfConformance.PdfUA1),
        })
        {
            var bytes = MixedKidsFile(claim);
            var text = Text(bytes);
            Assert.Contains("/Type /OBJR", text, StringComparison.Ordinal);
            // The integer kids are there too: a file that dropped the marked content would still hold the OBJR.
            Assert.Matches(@"/S /P[^>]*?/K \[0 ", text);
            var result = PdfPreflight.Validate(bytes, level);
            Assert.True(result.IsCompliant, $"{claim}: {Describe(result)}");
            Assert.DoesNotContain(result.Assertions, a => a.Severity == PreflightSeverity.Error);
        }
    }

    [Fact]
    public void ATwoPageFile_withAnMcr_isCompliantUnderPdfA2aAndUA1()
    {
        foreach (var (claim, level) in new[]
        {
            (KernelConformance.PdfA2a, PdfConformance.PdfA2A),
            (KernelConformance.PdfUA1, PdfConformance.PdfUA1),
        })
        {
            var bytes = TwoPagesFile(claim);
            var text = Text(bytes);
            Assert.Contains("/Type /MCR", text, StringComparison.Ordinal);
            var result = PdfPreflight.Validate(bytes, level);
            Assert.True(result.IsCompliant, $"{claim}: {Describe(result)}");
            Assert.DoesNotContain(result.Assertions, a => a.Severity == PreflightSeverity.Error);
        }
    }

    [Fact]
    public void ATaggedUriLink_isCompliantUnderUA1()
    {
        var bytes = LinkFile();
        Assert.Contains("/Type /OBJR", Text(bytes), StringComparison.Ordinal);
        var result = PdfPreflight.Validate(bytes, PdfConformance.PdfUA1);
        Assert.True(result.IsCompliant, Describe(result));
        Assert.DoesNotContain(result.Assertions, a => a.Severity == PreflightSeverity.Error);
    }
}
