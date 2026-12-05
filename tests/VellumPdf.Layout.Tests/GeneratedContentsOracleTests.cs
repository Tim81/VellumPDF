// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// External oracles for the table of contents and the index (#294): veraPDF checks the PDF/A claims,
/// qpdf the syntax and where each link goes, and pdftotext what a reader extracts. Each test first
/// asserts that the saved file holds the lines and their links, so a verdict is never about a file
/// that dodges the feature.
/// </summary>
public sealed class GeneratedContentsOracleTests
{
    // A table on page 1, three chapters with sections on pages 2 to 5, and an index after them. The
    // headings alternate between a user anchor and none, so both kinds of destination are used. The
    // names of the destinations and the text each stands for are recorded as the elements are added.
    private static (Document Doc, Dictionary<string, string> Texts) Build(PdfConformance claim, bool tagged)
    {
        var doc = FontReportSupport.NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, 300, 400);
        doc.Margins = new EdgeInsets(24);
        doc.Info.Title = "Generated contents";
        doc.Language = "en-US";
        if (tagged) doc.Tagged = true;
        var font = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        TextStyle Style(double size) => new() { FontRef = font, FontSize = size };

        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var added = 0;
        void Heading(string title, int level, string? anchor)
        {
            doc.Add(new Heading(title, Style(16 - (2 * level))) { Level = level, Anchor = anchor });
            texts[anchor ?? $"_vellum-toc-{added}"] = title;
            added++;
        }

        doc.Add(new TableOfContents { Depth = 2, EntryStyle = Style(11) });
        added++;
        for (var chapter = 1; chapter <= 3; chapter++)
        {
            doc.Add(new PageBreak());
            added++;
            Heading($"Chapter {chapter}", 0, chapter % 2 == 0 ? $"chapter{chapter}" : null);
            doc.Add(new Paragraph($"Opening of chapter {chapter}.", Style(10)) { Anchor = $"open{chapter}" });
            added++;
            Heading($"Section {chapter}.1", 1, null);
            doc.Add(new Paragraph($"Detail of section {chapter}.1.", Style(10)) { Anchor = $"detail{chapter}" });
            added++;
        }

        doc.Add(new PageBreak());
        added++;
        var index = new IndexElement { EntryStyle = Style(11) };
        index.Add("detail", "detail1", "detail3", "open2");
        index.Add("opening", "open1", "open2", "open3");
        doc.Add(index);
        texts["open1"] = "Opening of chapter 1.";
        texts["open2"] = "Opening of chapter 2.";
        texts["open3"] = "Opening of chapter 3.";
        texts["detail1"] = "Detail of section 1.1.";
        texts["detail2"] = "Detail of section 2.1.";
        texts["detail3"] = "Detail of section 3.1.";
        return (doc, texts);
    }

    private static string[] PdftotextPages(byte[] pdf, int pages)
    {
        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        var result = new string[pages];
        for (var page = 1; page <= pages; page++)
        {
            if (!ExternalTool.TryRun(
                    "pdftotext", ["-enc", "UTF-8", "-f", page.ToString(System.Globalization.CultureInfo.InvariantCulture), "-l", page.ToString(System.Globalization.CultureInfo.InvariantCulture), path, "-"],
                    out var exit, out var text, out var stderr, out var timedOut))
                OracleGate.Unavailable("pdftotext");
            Assert.True(exit == 0 && !timedOut, $"pdftotext exit {exit}, stderr: {stderr}");
            result[page - 1] = Regex.Replace(text, @"\s+", " ").Trim();
        }

        return result;
    }

    private static void AssertTheFileHoldsTheLines(byte[] pdf)
    {
        var pages = PdftotextPages(pdf, 5);

        // pdftotext reads the titles of the table as a column, then the labels as another.
        Assert.StartsWith("Chapter 1 Section 1.1 Chapter 2 Section 2.1 Chapter 3 Section 3.1 2 2 3 3 4 4", pages[0], StringComparison.Ordinal);
        Assert.Equal("detail, 2, 3, 4 opening, 2, 3, 4", pages[4]);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2u, false, "2u")]
    [InlineData(PdfConformance.PdfA2a, true, "2a")]
    [InlineData(PdfConformance.PdfA2b, false, "2b")]
    public void ATableAndAnIndex_passVeraPdf(PdfConformance claim, bool tagged, string flavour)
    {
        var (doc, texts) = Build(claim, tagged);
        using var _ = doc;
        var pdf = Save(doc);

        AssertTheFileHoldsTheLines(pdf);
        Assert.Empty(FontReportSupport.FailedRules(FontReportSupport.VeraPdf(flavour, pdf)));
    }

    [Fact]
    public void QpdfFindsNoFault_andEveryLinkLeadsToThePageOfItsHeadingOrAnchor()
    {
        var (doc, texts) = Build(PdfConformance.PdfA2u, tagged: false);
        using var _ = doc;
        var pdf = Save(doc);

        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut))
            OracleGate.Unavailable("qpdf");
        Assert.False(timedOut);
        Assert.True(exit == 0, $"qpdf --check exit {exit}\n{stdout}\n{stderr}");
        Assert.Contains("No syntax or stream encoding errors found", stdout, StringComparison.Ordinal);

        var links = QpdfLinkTargets(pdf);
        var readerPages = PdftotextPages(pdf, 5);

        // 6 headings, 2 links each, on the table; the index lists 3 pages for each of 2 terms.
        Assert.Equal(6 * 2, links.Count(l => l.Page == 0));
        Assert.Equal(6, links.Count(l => l.Page == 4));
        Assert.Equal(links.Count, links.Count(l => l.Page is 0 or 4));
        foreach (var (page, name, destPage) in links)
        {
            // Pages 2 to 4 hold the headings and the anchors; the table and the index are not searched.
            var expected = Array.FindIndex(readerPages, 1, 3, t => t.Contains(texts[name], StringComparison.Ordinal));
            Assert.True(expected >= 0, $"no page holds '{texts[name]}' for the link to {name}");
            Assert.True(destPage == expected, $"the link to {name} on page {page + 1} leads to page {destPage + 1}, but '{texts[name]}' is on page {expected + 1}");
        }
    }

    [Fact]
    public void PdftotextReadsTheLinesInOrder_withTheLabelsAfterTheTitles()
    {
        var (doc, _) = Build(PdfConformance.None, tagged: true);
        using var _d = doc;

        AssertTheFileHoldsTheLines(Save(doc));
    }
}
