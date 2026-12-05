// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// External oracles for the anchored block: veraPDF checks the PDF/A and PDF/UA claims, qpdf the
/// syntax and pdftotext what a reader extracts. Each test first asserts that the saved file holds
/// the blocks, in the form it should (a Div in reading order, one artifact with no marked content
/// inside), so a verdict is never about a file that dodges the feature. Files go in a directory made
/// under the temp path, because veraPDF can run as another user.
/// </summary>
public sealed class AnchoredBlockOracleTests : IDisposable
{
    private readonly string _dir;

    public AnchoredBlockOracleTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"vellumanchored_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    // A title page in the shape of a manual: a flow paragraph, a real-content block of two
    // paragraphs and an image at the bottom right, an artifact block of a rule at the top, and a
    // colophon block on the second page. All text is in an embedded font.
    private static Document Build(PdfConformance claim, bool tagged)
    {
        var doc = NewDoc(300, 400);
        doc.Conformance = claim;
        doc.Language = "en-US";
        doc.Info.Title = "Anchored blocks";
        if (tagged)
            doc.Tagged = true;

        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };
        var png = LayoutImage.FromBytes(ImageFixtures.Png()).Image;

        doc.Add(new Paragraph("Flow before", body));
        doc.Add(new AnchoredBlock(200) { IsArtifact = true, Position = AnchorPosition.TopCenter, OffsetY = 30 }
            .Add(new LineSeparator { LineWidth = 2 })
            .Add(new Paragraph("Decoration", body)));
        doc.Add(new AnchoredBlock(160) { Position = AnchorPosition.BottomRight, OffsetX = 20, OffsetY = 40 }
            .Add(new Paragraph("Title block", body) { SpaceAfter = 4 })
            .Add(new LayoutImage(png) { Width = 24, AltText = "A logo", SpaceAfter = 4 })
            .Add(new Paragraph("Edition note", body)));
        doc.Add(new Paragraph("Flow after", body) { SpaceAfter = 8 });
        doc.Add(new PageBreak());
        doc.Add(new AnchoredBlock(240) { RelativeTo = AnchorFrame.ContentArea, OffsetY = 200 }
            .Add(new Paragraph("Colophon", body)));
        doc.Add(new Paragraph("Second page flow", body));
        return doc;
    }

    private string Write(Document doc, string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Save(doc));
        return path;
    }

    private static void AssertTheFileHoldsTheBlocks(string path, bool tagged)
    {
        var pdf = File.ReadAllBytes(path);
        var pages = PageContents(pdf);
        Assert.Equal(2, pages.Count);

        // The real-content block's text, in the order of its elements, is on the first page between
        // the flow paragraphs, and the colophon is on the second.
        var strings = HexStrings(pages[0]);
        var before = Array.IndexOf(strings, HexOf(DejaVuPath, "Flow before"));
        var title = Array.IndexOf(strings, HexOf(DejaVuPath, "Title block"));
        var note = Array.IndexOf(strings, HexOf(DejaVuPath, "Edition note"));
        var after = Array.IndexOf(strings, HexOf(DejaVuPath, "Flow after"));
        Assert.True(before >= 0 && title > before && note > title && after > note, string.Join(",", strings));
        Assert.Contains(HexOf(DejaVuPath, "Colophon"), HexStrings(pages[1]));

        // The artifact block is one artifact, with the text and the rule in it.
        var start = pages[0].IndexOf("/Artifact BMC", StringComparison.Ordinal);
        Assert.True(start >= 0 || !tagged, "no artifact");
        if (tagged)
        {
            var inside = pages[0][start..pages[0].IndexOf("EMC", start, StringComparison.Ordinal)];
            Assert.Contains(HexOf(DejaVuPath, "Decoration"), inside, StringComparison.Ordinal);
            Assert.DoesNotContain("BDC", inside, StringComparison.Ordinal);
            Assert.Equal(
                "Document(P,Div(P,Figure,P),P,P,P)",
                StructTree(pdf));
        }
    }

    private static void AssertVeraPdfPasses(string path, string flavour)
    {
        ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report, out var stderr, out var timedOut, timeoutMs: 120_000);

        Assert.False(timedOut, "veraPDF timed out");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");

        // The failed rules, by clause and test number, so a failure names them.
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
    public void PdfA2u_withBlocks_passesVeraPdf_andQpdf()
    {
        using var doc = Build(PdfConformance.PdfA2u, tagged: false);
        var path = Write(doc, "a2u.pdf");

        AssertTheFileHoldsTheBlocks(path, tagged: false);
        AssertVeraPdfPasses(path, "2u");
        AssertQpdfClean(path);
    }

    [Fact]
    public void PdfA2a_withTaggedBlocks_isADivAndAnArtifactAndPassesVeraPdf()
    {
        using var doc = Build(PdfConformance.PdfA2a, tagged: true);
        var path = Write(doc, "a2a.pdf");

        AssertTheFileHoldsTheBlocks(path, tagged: true);
        AssertVeraPdfPasses(path, "2a");
    }

    [Fact]
    public void PdfUA1_withTaggedBlocks_isADivAndAnArtifactAndPassesVeraPdf_andQpdf()
    {
        using var doc = Build(PdfConformance.PdfUA1, tagged: true);
        var path = Write(doc, "ua1.pdf");

        AssertTheFileHoldsTheBlocks(path, tagged: true);
        AssertVeraPdfPasses(path, "ua1");
        AssertQpdfClean(path);
    }

    /// <summary>
    /// A PDF 2.0 file with tagged blocks is clean for qpdf, and pdftotext reads the real-content
    /// block between the paragraphs around it, where it was added, not where it is drawn.
    /// </summary>
    [Fact]
    public void APdf2File_withTaggedBlocks_isCleanForQpdf_andPdftotextReadsThemInTheOrderTheyWereAdded()
    {
        using var doc = Build(PdfConformance.None, tagged: true);
        var path = Write(doc, "pdf20.pdf");

        AssertTheFileHoldsTheBlocks(path, tagged: true);
        AssertQpdfClean(path);

        ExternalTool.TryRun("pdftotext", ["-raw", "-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);

        // pdftotext -raw reads the content stream order, so this proves the order the file holds the text in:
        // the block's text follows the flow paragraph before it and precedes the one after it.
        var flat = Regex.Replace(text, @"\s+", " ");
        var before = flat.IndexOf("Flow before", StringComparison.Ordinal);
        var title = flat.IndexOf("Title block", StringComparison.Ordinal);
        var after = flat.IndexOf("Flow after", StringComparison.Ordinal);
        Assert.True(before >= 0 && title > before && after > title, flat);
    }
}
