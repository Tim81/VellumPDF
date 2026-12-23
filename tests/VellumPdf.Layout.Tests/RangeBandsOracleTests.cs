// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// External oracles for the bands of page-label ranges (#789): veraPDF checks the PDF/A-2u, PDF/A-2a
/// and PDF/UA-1 claims, qpdf the syntax and pdftotext what a reader extracts from each page. The
/// document is the one the issue describes: a title page and a colophon with no bands, front matter
/// from iii with a roman footer, and a body from 1 whose footer reads "page x of N" for its own N
/// pages. Each test first asserts that the file holds the bands it should, so no verdict is about a
/// file that dodges the feature.
/// </summary>
public sealed class RangeBandsOracleTests : IDisposable
{
    private readonly string _dir;

    public RangeBandsOracleTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"vellumrange_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    private const int BodyPages = 3;

    private static Document Build(PdfConformance claim, bool tagged)
    {
        var doc = NewDoc(300, 300);
        doc.Conformance = claim;
        doc.Language = "en-US";
        doc.Info.Title = "Range bands";
        if (tagged)
            doc.Tagged = true;

        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 12 };
        var band = new TextStyle { FontRef = body.FontRef, FontSize = 10 };
        RunningBand Band(string text, bool rangePages = false) => new(text, band) { RangePagesToken = rangePages };
        Paragraph Tall(string text) => new(text, body) { Margins = new EdgeInsets(150, 0, 0, 0) };

        doc.Header = Band("Header");
        doc.Footer = Band("Footer {page}");

        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman) { NoHeader = true, NoFooter = true };
        doc.Add(Tall("Title"));
        doc.Add(new PageBreak());
        doc.Add(Tall("Colophon"));

        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 3) { Footer = Band("Front {page}") } });
        doc.Add(Tall("Preface"));
        doc.Add(new PageBreak());
        doc.Add(Tall("Foreword"));

        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band("page {page} of {rangepages}", true) } });
        for (var i = 1; i <= BodyPages; i++)
        {
            doc.Add(Tall($"Body {i}"));
            if (i < BodyPages) doc.Add(new PageBreak());
        }

        return doc;
    }

    private string Write(Document doc, string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Save(doc));
        return path;
    }

    private static string PageText(string path, int page)
    {
        var n = page.ToString(CultureInfo.InvariantCulture);
        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", "-layout", "-f", n, "-l", n, path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static void AssertTheFileHoldsTheBands(string path, bool tagged, bool typed = false)
    {
        var pages = PageContents(File.ReadAllBytes(path));
        Assert.Equal(7, pages.Count);

        // Pages i and ii hold no band operator: one text object each, which is the body's.
        Assert.Single(Regex.Matches(pages[0], @"(?m)^BT$"));
        Assert.Single(Regex.Matches(pages[1], @"(?m)^BT$"));
        Assert.DoesNotContain("/Artifact", pages[0], StringComparison.Ordinal);

        // Pages iii and iv: the body, the document's header and the range's footer. Pages 1 to 3 of the
        // body: the body, the document's header and the body's footer.
        for (var p = 2; p < 7; p++)
        {
            Assert.Equal(3, Regex.Matches(pages[p], @"(?m)^BT$").Count);
            if (typed)
            {
                Assert.Single(Regex.Matches(pages[p], @"(?m)^/Artifact <</Type /Pagination /Subtype /Header>> BDC$"));
                Assert.Single(Regex.Matches(pages[p], @"(?m)^/Artifact <</Type /Pagination /Subtype /Footer>> BDC$"));
            }
            else if (tagged)
            {
                Assert.Equal(2, Regex.Matches(pages[p], @"(?m)^/Artifact BMC$").Count);
            }
        }
    }

    private static void AssertTheTextOfEachPage(string path)
    {
        Assert.Equal("Title", PageText(path, 1));
        Assert.Equal("Colophon", PageText(path, 2));
        Assert.Equal("Header Preface Front iii", PageText(path, 3));
        Assert.Equal("Header Foreword Front iv", PageText(path, 4));
        for (var i = 1; i <= BodyPages; i++)
            Assert.Equal($"Header Body {i} page {i} of {BodyPages}", PageText(path, 4 + i));
    }

    private static void AssertTheLabelsOfEachPage(string path)
    {
        // The label ranges the file holds, read by qpdf: roman from page 1, roman from iii at page 3,
        // decimal from 1 at page 5.
        ExternalTool.TryRun("qpdf", ["--json", "--json-key=pagelabels", path], out _, out var json, out var stderr, out var timedOut);
        Assert.False(timedOut, stderr);
        var flat = Regex.Replace(json, @"\s+", "");
        Assert.Contains("\"index\":0", flat, StringComparison.Ordinal);
        Assert.Contains("\"index\":2", flat, StringComparison.Ordinal);
        Assert.Contains("\"index\":4", flat, StringComparison.Ordinal);
    }

    private static void AssertVeraPdfPasses(string path, string flavour)
    {
        ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);

        Assert.False(timedOut, "veraPDF timed out");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");

        var failed = Regex.Matches(report, @"<ruleSummary\b[^>]*\bstatus=""failed""[^>]*>")
            .Select(m => Regex.Match(m.Value, @"clause=""([^""]*)""").Groups[1].Value + "#" + Regex.Match(m.Value, @"testNumber=""([^""]*)""").Groups[1].Value)
            .ToArray();
        Assert.Empty(failed);
        Assert.True(
            report.Contains("isCompliant=\"true\"", StringComparison.Ordinal),
            $"veraPDF reported the document non-compliant (exit {exit}).\n{report}");
    }

    private static void AssertQpdfClean(string path)
    {
        ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut);
        Assert.False(timedOut, "qpdf --check timed out, or its output could not be fully captured.");
        Assert.True(
            stdout.Contains("No syntax or stream encoding errors found", StringComparison.Ordinal),
            $"qpdf --check did not report a clean verdict (exit {exit}).\nstdout: {stdout}\nstderr: {stderr}");
    }

    [Fact]
    public void PdfA2u_withRangeBands_passesVeraPdf_andQpdf()
    {
        using var doc = Build(PdfConformance.PdfA2u, tagged: false);
        var path = Write(doc, "a2u.pdf");

        AssertTheFileHoldsTheBands(path, tagged: false);
        AssertVeraPdfPasses(path, "2u");
        AssertQpdfClean(path);
    }

    [Fact]
    public void PdfA2a_withRangeBands_passesVeraPdf_andQpdf()
    {
        using var doc = Build(PdfConformance.PdfA2a, tagged: true);
        var path = Write(doc, "a2a.pdf");

        AssertTheFileHoldsTheBands(path, tagged: true);
        AssertVeraPdfPasses(path, "2a");
        AssertQpdfClean(path);
    }

    [Fact]
    public void PdfUA1_withRangeBands_passesVeraPdf_andQpdf()
    {
        using var doc = Build(PdfConformance.PdfUA1, tagged: true);
        var path = Write(doc, "ua1.pdf");

        AssertTheFileHoldsTheBands(path, tagged: true, typed: true);
        AssertVeraPdfPasses(path, "ua1");
        AssertQpdfClean(path);
    }

    [Fact]
    public void Pdftotext_readsTheTextOfEachPage_andQpdfTheLabelRanges()
    {
        using var doc = Build(PdfConformance.None, tagged: true);
        var path = Write(doc, "plain.pdf");

        AssertTheFileHoldsTheBands(path, tagged: true);
        AssertQpdfClean(path);
        AssertTheTextOfEachPage(path);
        AssertTheLabelsOfEachPage(path);
    }
}
