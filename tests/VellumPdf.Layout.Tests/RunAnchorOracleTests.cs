// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.LinkSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A document with anchors on runs in a paragraph that splits, a heading, a list item, a table
/// cell and a note block, with a link and a page reference to each, built once for every claim
/// that allows links and once without links for PDF/UA-1. veraPDF, <c>qpdf --check</c> and the
/// JSON of qpdf say the file is valid and each named destination is on the expected page, and
/// <c>pdftotext -bbox</c> says the destination of one run lies on the line of its word. The
/// fixtures use the members of Layout alone (#719).
/// </summary>
public sealed class RunAnchorOracleTests
{
    private static readonly string[] Names = ["para", "head", "item", "cell", "note"];

    private static Document Build(PdfConformance conformance, bool links)
    {
        var doc = FontReportSupport.NewDocument(conformance);
        doc.PageSize = new PdfRectangle(0, 0, 300, 300);
        doc.Margins = new EdgeInsets(30);
        doc.Info.Title = "Run anchors";
        doc.Language = "en-US";
        if (conformance is PdfConformance.PdfA2a or PdfConformance.PdfUA1) doc.Tagged = true;
        var font = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        TextStyle Plain() => new() { FontRef = font, FontSize = 11 };
        TextStyle To(string name) => new() { FontRef = font, FontSize = 11, LinkAnchor = name };
        var words = string.Concat(Enumerable.Range(0, 140).Select(i => "word" + i.ToString("000", CultureInfo.InvariantCulture) + " "));

        if (links)
        {
            doc.Add(new Paragraph(
            [
                new TextRun("Contents: paragraph on page ", Plain()),
                TextRun.PageReference("para", Plain()),
                new TextRun(", ", Plain()),
                new TextRun("heading", To("head")),
                new TextRun(", ", Plain()),
                new TextRun("item", To("item")),
                new TextRun(", ", Plain()),
                new TextRun("cell", To("cell")),
                new TextRun(", note on page ", Plain()),
                TextRun.PageReference("note", Plain()),
            ]));
        }

        doc.Add(new Paragraph([new TextRun(words, Plain()), new TextRun("ANCHORED ", Plain()) { Anchor = "para" }, new TextRun(words, Plain())]));
        doc.Add(new Heading([new TextRun("A heading with ", Plain()), new TextRun("anchored", Plain()) { Anchor = "head" }, new TextRun(" words", Plain())]));
        doc.Add(new ListElement { DefaultStyle = Plain() }.Add(
            new ListItem([new TextRun("List item ", Plain()), new TextRun("anchored", Plain()) { Anchor = "item" }])));
        var table = new TableElement { DefaultCellStyle = Plain() }.SetColumnWidths(120, 120);
        var row = table.AddRow();
        row.AddCell(new Cell("beside"));
        row.AddCell(new Cell([new TextRun("Cell ", Plain()), new TextRun("anchored", Plain()) { Anchor = "cell" }]));
        doc.Add(table);
        doc.Add(new PageBreak());
        doc.Add(new NoteBlock().Add(new Paragraph([new TextRun("Note ", Plain()), new TextRun("anchored", Plain()) { Anchor = "note" }])));
        return doc;
    }

    private static string Flavour(PdfConformance c) => c switch
    {
        PdfConformance.PdfA2a => "2a",
        PdfConformance.PdfA2b => "2b",
        PdfConformance.PdfA2u => "2u",
        _ => "ua1",
    };

    public static TheoryData<PdfConformance, bool> Claims() => new()
    {
        { PdfConformance.None, true },
        { PdfConformance.PdfA2b, true },
        { PdfConformance.PdfA2u, true },
        { PdfConformance.PdfA2a, true },
        { PdfConformance.PdfUA1, false },
    };

    [Theory]
    [MemberData(nameof(Claims))]
    public void TheFile_isValid_andEveryNamedDestinationIsOnItsPage(PdfConformance conformance, bool links)
    {
        using var doc = Build(conformance, links);
        var pdf = FontReportSupport.Save(doc);

        // The change is in the file: a destination for every run, and links and references to it.
        var dests = NoteBlockSupport.Dests(pdf);
        Assert.Equal(Names.Order(), dests.Keys.Order());
        if (links)
        {
            foreach (var name in new[] { "head", "item", "cell" })
                Assert.Contains(Links(pdf), l => l.Dest == name);
        }

        if (conformance != PdfConformance.None)
            Assert.Empty(FontReportSupport.FailedRules(FontReportSupport.VeraPdf(Flavour(conformance), pdf)));

        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("anchors.pdf");
        File.WriteAllBytes(path, pdf);

        if (!ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut))
            OracleGate.Unavailable("qpdf");
        Assert.False(timedOut);
        Assert.True(exit == 0, $"qpdf --check exit {exit}\n{stdout}\n{stderr}");
        Assert.Contains("No syntax or stream encoding errors found", stdout, StringComparison.Ordinal);

        // qpdf's own reading of the name tree and the page tree: the paragraph's run is on the
        // second page, the rest of the first, and the note block's on the last.
        var onPage = DestinationPages(path);
        Assert.Equal(Names.Order(), onPage.Keys.Order());
        var pageCount = onPage.Values.Max();
        Assert.True(onPage["para"] >= 2, "the anchored run is past the first page of its paragraph");
        Assert.Equal(pageCount, onPage["note"]);
        foreach (var name in new[] { "head", "item", "cell" })
            Assert.InRange(onPage[name], onPage["para"], pageCount);

        // Each destination page is the one the file's own reader says holds the word.
        foreach (var (name, page) in onPage)
            Assert.Equal(dests[name].Page + 1, page);
    }

    /// <summary>The 1-based page of every named destination, from the JSON qpdf writes for the file.</summary>
    private static Dictionary<string, int> DestinationPages(string path)
    {
        if (!ExternalTool.TryRun("qpdf", ["--json=2", path], out var exit, out var json, out var stderr, out var timedOut))
            OracleGate.Unavailable("qpdf");
        Assert.False(timedOut);
        Assert.True(exit == 0, $"qpdf --json exit {exit}\n{stderr}");

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var objects = root.GetProperty("qpdf")[1];
        var pageOf = new Dictionary<string, int>();
        foreach (var page in root.GetProperty("pages").EnumerateArray())
            pageOf[page.GetProperty("object").GetString()!] = page.GetProperty("pageposfrom1").GetInt32();

        JsonElement ValueOf(string reference) => objects.GetProperty("obj:" + reference).GetProperty("value");

        var catalog = ValueOf(objects.GetProperty("trailer").GetProperty("value").GetProperty("/Root").GetString()!);
        var names = catalog.GetProperty("/Names");
        var tree = names.GetProperty("/Dests");
        var result = new Dictionary<string, int>();
        var entries = tree.GetProperty("/Names").EnumerateArray().ToList();
        for (var i = 0; i + 1 < entries.Count; i += 2)
        {
            var name = entries[i].GetString()!;
            var key = Regex.Replace(name, "^u:", string.Empty);
            var destination = entries[i + 1].ValueKind == JsonValueKind.String
                ? ValueOf(entries[i + 1].GetString()!)
                : entries[i + 1];
            var target = destination.ValueKind == JsonValueKind.Array ? destination[0] : destination.GetProperty("/D")[0];
            result[key] = pageOf[target.GetString()!];
        }

        return result;
    }

    [Fact]
    public void TheDestinationOfARun_liesOnTheLineOfItsWord_asPopplerPlacesTheWord()
    {
        // 50 lines of words at 11 pt DejaVu Sans; the run is one word, far down.
        using var doc = FontReportSupport.NewDocument(PdfConformance.None);
        doc.PageSize = new PdfRectangle(0, 0, 300, 300);
        doc.Margins = new EdgeInsets(30);
        var font = doc.UseTrueTypeFont(FontReportSupport.DejaVuBytes);
        var style = new TextStyle { FontRef = font, FontSize = 11 };
        var lead = string.Concat(Enumerable.Range(0, 90).Select(i => "alpha" + i.ToString("000", CultureInfo.InvariantCulture) + " "));
        doc.Add(new Paragraph(
        [
            new TextRun(lead, style),
            new TextRun("TARGETWORD ", style) { Anchor = "t" },
            new TextRun(lead, style),
        ]));
        var pdf = FontReportSupport.Save(doc);

        using var dir = new FontReportSupport.TempDir();
        var path = dir.Path("bbox.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("pdftotext", ["-bbox", path, "-"], out var exit, out var html, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.True(exit == 0 && !timedOut, $"pdftotext exit {exit}: {stderr}");

        // The page the word is on, and its box in top-down coordinates.
        var pages = Regex.Split(html, "<page ").Skip(1).ToList();
        var pageIndex = pages.FindIndex(p => p.Contains(">TARGETWORD<", StringComparison.Ordinal));
        Assert.True(pageIndex >= 0, "poppler found the word");
        var word = Regex.Match(pages[pageIndex], @"<word xMin=""[\d.]+"" yMin=""(?<y0>[\d.]+)"" xMax=""[\d.]+"" yMax=""(?<y1>[\d.]+)"">TARGETWORD</word>");
        Assert.True(word.Success);
        var yMin = double.Parse(word.Groups["y0"].Value, CultureInfo.InvariantCulture);
        var yMax = double.Parse(word.Groups["y1"].Value, CultureInfo.InvariantCulture);

        // The words of the line above, to tell line k from line k-1.
        var yMins = Regex.Matches(pages[pageIndex], @"<word xMin=""[\d.]+"" yMin=""(?<y>[\d.]+)""")
            .Select(m => double.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture)).Distinct().Order().ToList();
        var above = yMins.Where(y => y < yMin - 0.01).DefaultIfEmpty(double.NegativeInfinity).Max();

        // The destination, in top-down coordinates: the page is 300 pt tall.
        var dest = NoteBlockSupport.Dests(pdf)["t"];
        Assert.Equal(pageIndex, dest.Page);
        var top = 300 - dest.Top;

        // The top of the line lies above the word's box and below the box of the line above it.
        Assert.True(top < yMin, $"the destination {top} is not above the word at {yMin}");
        Assert.True(top > above, $"the destination {top} is not below the line above, whose words start at {above}");
        Assert.True(top < yMax);
    }

    [Fact]
    public void ThisFile_namesNoKernelRendererOrCanvasType_theMembersOfLayoutAreEnough()
    {
        var source = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "RunAnchorOracleTests.cs"));

        // The names are assembled so that this check does not find itself.
        foreach (var name in new[] { "I" + "Renderer", "Pdf" + "Canvas", "Pdf" + "Document", "Draw" + "Context" })
            Assert.DoesNotContain(name, source, StringComparison.Ordinal);
    }
}
