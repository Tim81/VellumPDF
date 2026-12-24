// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Conformance.Rules;
using VellumPdf.Conformance.Tests.Oracle;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Reader;
using VellumPdf.TestSupport;
using Claim = VellumPdf.Document.PdfConformance;

namespace VellumPdf.Conformance.Tests;

/// <summary>veraPDF's and qpdf's verdicts on files that hold the property-list constructs.</summary>
public sealed class PdfCanvasPropertyListOracleTests
{
    // A P holding a Span, between artifacts of each shape.
    private static byte[] Build(Claim claim, string? documentLanguage, string? spanLanguage)
    {
        using var doc = new PdfDocument { Conformance = claim, Tagged = true, Language = documentLanguage };
        doc.Info.Title = "Property lists";
        var page = doc.AddPage(PageSize.A4);
        var handle = doc.EmbedStandard14Font(Standard14.Helvetica);
        doc.RegisterEmbeddedFontUsage(page, handle);

        var canvas = new PdfCanvas(page);
        canvas.BeginArtifactMarkedContent(
            PdfArtifactType.Pagination, PdfArtifactSubtype.Header, new PdfRectangle(72, 800, 200, 802),
            PdfPageEdges.Top | PdfPageEdges.Left);
        canvas.Rectangle(72, 800, 128, 2).Fill().EndMarkedContent();
        canvas.BeginArtifactMarkedContent(PdfArtifactType.Background, bbox: new PdfRectangle(0, 0, 10, 10));
        canvas.Rectangle(0, 0, 10, 10).Fill().EndMarkedContent();
        canvas.BeginArtifactMarkedContent(null);
        canvas.Rectangle(72, 60, 128, 2).Fill().EndMarkedContent();

        var mcid = canvas.BeginMarkedContent("P");
        canvas.BeginSpanMarkedContent(spanLanguage, "Text");
        canvas.BeginText().SetFontByName(handle.ResourceName, 12).SetTextMatrix(1, 0, 0, 1, 72, 720);
        canvas.ShowEmbeddedText(handle, "Text");
        canvas.EndText().EndMarkedContent().EndMarkedContent();
        canvas.Finish();

        var root = new PdfStructElem("Document");
        root.AddChild(new PdfStructElem("P") { Page = page, Mcid = mcid });
        doc.RegisterStructElem(root);

        var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static string Content(byte[] pdf)
    {
        using var reader = PdfReader.Open(pdf);
        var context = new PreflightContext(reader, PdfConformance.PdfUA1, []);
        return Encoding.Latin1.GetString(ContentStreamUsage.GetPageContent(context, context.EnumeratePages().First())!);
    }

    private static List<string> FailedRules(byte[] pdf, string flavour)
    {
        var path = Path.Combine(Path.GetTempPath(), $"vellum_proplist_{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, pdf);
        try
        {
            var report = VeraPdf.Report(path, flavour);
            // The run must have validated, or an empty list proves nothing.
            Assert.Contains("isCompliant=", report, StringComparison.Ordinal);
            return [.. Regex.Matches(report, "<rule specification=\"[^\"]+\" clause=\"([^\"]+)\" testNumber=\"(\\d+)\" status=\"failed\"")
                .Select(m => $"{m.Groups[1].Value}-{m.Groups[2].Value}")];
        }
        finally
        {
            File.Delete(path);
        }
    }

    // Neither file has a Lang on the catalog or on a structure element, so the Span's is the only one.
    [Fact]
    public void TheLangOfASpanIsSeenByVeraPdf()
    {
        VeraPdf.EnsureAvailable();
        var without = Build(Claim.None, null, null);
        var with = Build(Claim.None, null, "en-GB");
        Assert.Contains("/Span <</ActualText (Text)>> BDC", Content(without), StringComparison.Ordinal);
        Assert.Contains("/Span <</Lang (en-GB) /ActualText (Text)>> BDC", Content(with), StringComparison.Ordinal);

        Assert.Contains("7.2-30", FailedRules(without, "ua1"));
        Assert.DoesNotContain("7.2-30", FailedRules(with, "ua1"));
    }

    [Theory]
    [InlineData(Claim.PdfA2a, "2a")]
    [InlineData(Claim.PdfUA1, "ua1")]
    public void AFileWithTheConstructsPassesVeraPdf(Claim claim, string flavour)
    {
        VeraPdf.EnsureAvailable();
        var pdf = Build(claim, "en-US", "en-GB");
        var content = Content(pdf);
        Assert.Contains("/Type /Pagination /Subtype /Header /BBox [72 800 200 802] /Attached [/Top /Left]", content, StringComparison.Ordinal);
        Assert.Contains("/Type /Background /BBox [0 0 10 10]", content, StringComparison.Ordinal);
        Assert.Contains("/ActualText (Text)", content, StringComparison.Ordinal);

        Assert.Empty(FailedRules(pdf, flavour));
    }

    [Fact]
    public void QpdfChecksAFileWithTheConstructs()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vellum_proplist_{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, Build(Claim.PdfUA1, "en-US", "en-GB"));
        try
        {
            if (!ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut))
                OracleGate.Unavailable("qpdf");
            Assert.False(timedOut);
            Assert.True(exit == 0, $"{stdout}\n{stderr}");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
