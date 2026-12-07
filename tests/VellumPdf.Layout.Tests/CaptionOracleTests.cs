// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// External oracles for captions (#295): veraPDF checks the PDF/UA-1, PDF/A-2a and PDF/A-2u claims,
/// qpdf the syntax and pdftotext the order a reader extracts. Each test first asserts that the
/// saved file holds the captions where they are meant to be, so a verdict is never about a file
/// that leaves the feature out. Files go in a directory made under the temp path, because veraPDF
/// can run as another user.
/// </summary>
public sealed class CaptionOracleTests : IDisposable
{
    private readonly string _dir;

    public CaptionOracleTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"vellumcaption_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    // A table with a header row, split over two pages, with its caption before; a table with its
    // caption after; a list; and an image whose caption follows it.
    private static Document Build(PdfConformance claim, bool tagged)
    {
        var doc = Doc(tagged: tagged);
        doc.Conformance = claim;
        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };

        var before = new TableElement { DefaultCellStyle = body, Caption = new Caption("Table 1. Before", body) };
        before.SetColumnWidths(200);
        before.AddHeaderRow().AddCell("Head");
        for (var i = 1; i <= 16; i++) before.AddRow().AddCell("B" + i);
        doc.Add(before);

        var after = new TableElement
        {
            DefaultCellStyle = body,
            Caption = new Caption("Table 2. After", body),
            CaptionPlacement = CaptionPlacement.After,
        };
        after.SetColumnWidths(200);
        after.AddHeaderRow().AddCell("Head");
        for (var i = 1; i <= 3; i++) after.AddRow().AddCell("A" + i);
        doc.Add(after);

        var list = new ListElement(ListStyle.Unordered) { DefaultStyle = body, Caption = new Caption("List 1. Items", body) };
        list.Add("one").Add("two");
        doc.Add(list);

        doc.Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
        {
            Width = 60,
            AltText = "A small picture",
            Caption = new Caption("Figure 1. Picture", body),
        });
        return doc;
    }

    private static void AssertTheFileHoldsTheCaptions(byte[] pdf, bool tagged)
    {
        // An untagged file has no structure to read; the order test reads its text back instead.
        if (!tagged) return;
        var tree = Tree(pdf);
        Assert.Contains("Table(Caption(P),TR(", tree, StringComparison.Ordinal);
        Assert.Contains("Caption(P))", tree, StringComparison.Ordinal);
        Assert.Contains("L(Caption(P),LI(", tree, StringComparison.Ordinal);
        Assert.Contains("Div(Figure,Caption(P))", tree, StringComparison.Ordinal);
    }

    private string Write(Document doc, string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Save(doc));
        return path;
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

    [Theory]
    [InlineData(PdfConformance.PdfUA1, "ua1", true)]
    [InlineData(PdfConformance.PdfA2a, "2a", true)]
    [InlineData(PdfConformance.PdfA2u, "2u", false)]
    public void CaptionedTablesListsAndImages_passVeraPdfAndQpdf(PdfConformance claim, string flavour, bool tagged)
    {
        using var doc = Build(claim, tagged);
        var path = Write(doc, flavour + ".pdf");

        AssertTheFileHoldsTheCaptions(File.ReadAllBytes(path), tagged);
        AssertVeraPdfPasses(path, flavour);
        AssertQpdfClean(path);
    }

    /// <summary>
    /// pdftotext reads each caption once, before the rows of a table and the items of a list, after
    /// the rows of a table whose caption is placed after, and after the image.
    /// </summary>
    [Fact]
    public void Pdftotext_readsEachCaptionOnce_inTheOrderOfItsPlacement()
    {
        using var doc = Build(PdfConformance.PdfA2u, tagged: false);
        var path = Write(doc, "order.pdf");
        AssertTheFileHoldsTheCaptions(File.ReadAllBytes(path), tagged: false);

        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        var flat = Regex.Replace(text, @"\s+", " ");

        foreach (var caption in new[] { "Table 1. Before", "Table 2. After", "List 1. Items", "Figure 1. Picture" })
            Assert.Single(Regex.Matches(flat, Regex.Escape(caption)));

        static int At(string s, string needle) => s.IndexOf(needle, StringComparison.Ordinal);
        Assert.True(At(flat, "Table 1. Before") < At(flat, "Head"), flat);
        Assert.True(At(flat, "A3") < At(flat, "Table 2. After"), flat);
        Assert.True(At(flat, "List 1. Items") < At(flat, "one"), flat);
        Assert.True(At(flat, "Table 2. After") < At(flat, "List 1. Items"), flat);
        Assert.True(At(flat, "List 1. Items") < At(flat, "Figure 1. Picture"), flat);
    }
}
