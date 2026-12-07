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
/// External oracles for numbered captions (#301): veraPDF checks the PDF/A-2a, PDF/A-2u and PDF/UA-1
/// claims, qpdf the syntax, and pdftotext the text a reader extracts. Each test first asserts that
/// the saved file holds the numbers, so a verdict is never about a file that leaves the feature out.
/// Files go in a directory made under the temp path, because veraPDF can run as another user.
/// </summary>
public sealed class CaptionNumberingOracleTests : IDisposable
{
    private readonly string _dir;

    public CaptionNumberingOracleTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"vellumcaptionnum_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best-effort: the directory may be locked or gone */ }
        catch (UnauthorizedAccessException) { /* best-effort: a locked file on Windows */ }
    }

    // Two tables (one split over pages), a list and two images, one in an anchored block, each with a
    // numbered caption, and an image in an artifact block whose caption takes no number.
    private static Document Build(PdfConformance claim, bool tagged)
    {
        var doc = Doc(tagged: tagged);
        doc.Conformance = claim;
        doc.CaptionNumbering = new CaptionNumbering
        {
            Figures = new CaptionCounter { Label = "Figuur", Suffix = ":" },
            Tables = new CaptionCounter { Label = "Tabel", Suffix = ":" },
            Lists = new CaptionCounter { Label = "Lijst", Suffix = ":" },
        };
        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };

        var before = new TableElement { DefaultCellStyle = body, Caption = new Caption("Voor", body) };
        before.SetColumnWidths(200);
        before.AddHeaderRow().AddCell("Head");
        for (var i = 1; i <= 16; i++) before.AddRow().AddCell("B" + i);
        doc.Add(before);

        var after = new TableElement { DefaultCellStyle = body, Caption = new Caption("Na", body), CaptionPlacement = CaptionPlacement.After };
        after.SetColumnWidths(200);
        after.AddHeaderRow().AddCell("Head");
        for (var i = 1; i <= 3; i++) after.AddRow().AddCell("A" + i);
        doc.Add(after);

        var list = new ListElement(ListStyle.Unordered) { DefaultStyle = body, Caption = new Caption("Items", body) };
        list.Add("one").Add("two");
        doc.Add(list);

        doc.Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 60, AltText = "A small picture", Caption = new Caption("Plaatje", body) });
        doc.Add(new AnchoredBlock(150) { Position = AnchorPosition.TopRight, RelativeTo = AnchorFrame.Page }
            .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 40, AltText = "Another", Caption = new Caption("Blok", body) }));
        return doc;
    }

    private string Write(Document doc, string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Save(doc));
        return path;
    }

    // What pdftotext reads, with white space as one space; asserted before any verdict is read.
    private static string AssertTheFileHoldsTheNumbers(string path, bool tagged)
    {
        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        var flat = Regex.Replace(text, @"\s+", " ");
        foreach (var number in new[] { "Tabel 1: Voor", "Tabel 2: Na", "Lijst 1: Items", "Figuur 1: Plaatje", "Figuur 2: Blok" })
            Assert.Single(Regex.Matches(flat, Regex.Escape(number)));

        if (tagged)
        {
            var tree = Tree(File.ReadAllBytes(path));
            Assert.Equal(5, Regex.Matches(tree, @"Caption\(P\)").Count);
            Assert.Equal(5, Regex.Matches(tree, "Caption").Count);
        }

        return flat;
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

    // A table, a list and an image under a numbered heading, each with an anchor and a numbered caption,
    // and a paragraph that names all three: with the label, without it, and with it again.
    private static Document BuildWithReferences(PdfConformance claim, bool tagged)
    {
        var doc = Doc(tagged: tagged);
        doc.Conformance = claim;
        doc.HeadingNumbering = new HeadingNumbering();
        doc.CaptionNumbering = new CaptionNumbering
        {
            Figures = new CaptionCounter { Label = "Figuur", Suffix = ":", ChapterLevel = 0 },
            Tables = new CaptionCounter { Label = "Tabel", Suffix = ":", ChapterLevel = 0 },
            Lists = new CaptionCounter { Label = "Lijst", Suffix = ":", ChapterLevel = 0 },
        };
        var body = new TextStyle { FontRef = doc.LoadTrueTypeFont(DejaVuPath), FontSize = 10 };
        doc.Add(new Heading("Hoofdstuk", body));

        var table = new TableElement { DefaultCellStyle = body, Caption = new Caption("Voor", body), Anchor = "tb" };
        table.SetColumnWidths(200);
        table.AddRow().AddCell("B1");
        doc.Add(table);
        doc.Add(new ListElement(ListStyle.Unordered) { DefaultStyle = body, Caption = new Caption("Items", body), Anchor = "ls" }.Add("one"));
        doc.Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
        {
            Width = 60,
            AltText = "A small picture",
            Caption = new Caption("Plaatje", body),
            Anchor = "im",
        });
        doc.Add(new Paragraph([
            new TextRun("Zie ", body), TextRun.CaptionReference("tb", body),
            new TextRun(", ", body), TextRun.CaptionReference("ls", body, includeLabel: false),
            new TextRun(" en ", body), TextRun.CaptionReference("im", body),
        ]));
        return doc;
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, "2a", true)]
    [InlineData(PdfConformance.PdfA2u, "2u", false)]
    public void CaptionReferences_passVeraPdfAndQpdf_andReadAsTheNumbers(PdfConformance claim, string flavour, bool tagged)
    {
        using var doc = BuildWithReferences(claim, tagged);
        var path = Write(doc, "ref-" + flavour + ".pdf");

        // Asserted before any verdict: the file holds the references and the captions they name.
        ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut);
        Assert.False(timedOut);
        Assert.True(exit == 0, stderr);
        var flat = Regex.Replace(text, @"\s+", " ");
        Assert.Single(Regex.Matches(flat, Regex.Escape("Zie Tabel 1.1, 1.1 en Figuur 1.1")));
        foreach (var caption in new[] { "Tabel 1.1: Voor", "Lijst 1.1: Items", "Figuur 1.1: Plaatje" })
            Assert.Single(Regex.Matches(flat, Regex.Escape(caption)));

        AssertVeraPdfPasses(path, flavour);
        AssertQpdfClean(path);
    }

    [Theory]
    [InlineData(PdfConformance.PdfUA1, "ua1", true)]
    [InlineData(PdfConformance.PdfA2a, "2a", true)]
    [InlineData(PdfConformance.PdfA2u, "2u", false)]
    public void NumberedCaptions_passVeraPdfAndQpdf(PdfConformance claim, string flavour, bool tagged)
    {
        using var doc = Build(claim, tagged);
        var path = Write(doc, flavour + ".pdf");

        AssertTheFileHoldsTheNumbers(path, tagged);
        AssertVeraPdfPasses(path, flavour);
        AssertQpdfClean(path);
    }
}
