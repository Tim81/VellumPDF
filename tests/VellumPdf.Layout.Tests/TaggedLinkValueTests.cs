// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>What a tagged link is written as (ISO 32000-1, 14.8.4.4.2; ISO 14289-1, 7.18.5).</summary>
public sealed class TaggedLinkValueTests
{
    private const string U = "https://example.com/a";

    private static (byte[] Bytes, TaggedLinkSupport Read) Save(
        Action<Document, Func<string?, TextStyle>> build, PdfConformance claim = PdfConformance.PdfUA1)
    {
        using var doc = NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, 360, 200);
        doc.Margins = new EdgeInsets(20);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        build(doc, uri => new TextStyle { FontRef = font, FontSize = 11, LinkUri = uri });
        using var ms = new MemoryStream();
        doc.Save(ms);
        return (ms.ToArray(), new TaggedLinkSupport(ms.ToArray()));
    }

    private static List<string> Kids(TaggedLinkSupport read, string type) => read.Kids(Assert.Single(read.Elements(type)));

    private static void Containers(Document doc, Func<string?, TextStyle> s)
    {
        TextRun[] Runs() => [new("a ", s(null)), new("link", s(U)), new(" z", s(null))];
        doc.Add(new Heading(Runs()) { Level = 0 });
        doc.Add(new Paragraph(Runs()));
        doc.Add(new ListElement { DefaultStyle = s(null), Caption = new Caption(Runs()) }.Add(new ListItem(Runs())));
        doc.Add(new NoteBlock().Add(new Paragraph(Runs())));
        doc.Add(new AnchoredBlock(150).Add(new Paragraph(Runs())));
    }

    private static void Cells(Document doc, Func<string?, TextStyle> s)
    {
        var table = new TableElement();
        table.SetColumnWidths(100, 100);
        table.AddHeaderRow().AddCell(new Cell([new("head ", s(null)), new("link", s(U))])).AddCell(new Cell("plain") { Style = s(null) });
        for (var i = 0; i < 6; i++)
        {
            table.AddRow()
                .AddCell(new Cell([new("see ", s(null)), new("a link that wraps over lines", s(U))]))
                .AddCell(new Cell("a string cell that links") { Style = s(U) });
        }

        doc.Add(table);
    }

    [Fact]
    public void TheLinkStandsBetweenTheTextBeforeItAndTheTextAfterIt_inEveryContainer()
    {
        var (_, read) = Save(Containers);
        var links = read.LinkElements();
        Assert.Equal(6, links.Count);
        var parents = read.Elements("H1").Concat(read.Elements("P")).Where(e => read.Kids(e).Contains("Link")).ToList();
        Assert.Equal(6, parents.Count);
        Assert.All(parents, p => Assert.Equal(["mcid", "Link", "mcid"], read.Kids(p)));
        var annotations = read.Annotations();
        Assert.Equal(6, annotations.Count);
        Assert.Equal(
            annotations.Select(a => "obj:" + a.ToString(CultureInfo.InvariantCulture)),
            links.Select(l => read.Kids(l)[1]));
        Assert.All(links, l => Assert.Equal("mcid", read.Kids(l)[0]));
        Assert.All(links, l => Assert.Equal(2, read.Kids(l).Count));
    }

    [Fact]
    public void TheStructParentOfEachAnnotationLeadsBackToItsLinkElement()
    {
        var (_, read) = Save(Containers);
        var links = read.LinkElements();
        var root = read[read.RootNumber()];
        var tree = read[int.Parse(Regex.Match(root, @"/ParentTree (\d+) 0 R").Groups[1].Value, CultureInfo.InvariantCulture)];

        var back = read.Annotations().Select(a =>
        {
            var key = Regex.Match(read[a], @"/StructParent (\d+)").Groups[1].Value;
            Assert.NotEmpty(key);
            return int.Parse(Regex.Match(tree, $@"(?<![\d ]0 ){key} (\d+) 0 R").Groups[1].Value, CultureInfo.InvariantCulture);
        }).ToList();

        Assert.Equal(links, back);
    }

    // The quadrilaterals are checked against the rectangles the same document writes with no claim,
    // one for each styled piece of a line.
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Justify)]
    [InlineData(HorizontalAlignment.Right)]
    public void TheQuadsCoverWhatTheRectanglesCovered_bottomLeftFirstAndCounterclockwise(HorizontalAlignment alignment)
    {
        void Build(Document d, Func<string?, TextStyle> s) => d.Add(new Paragraph(
        [
            new("see ", s(null)), new("one two three four five six seven ", s(U)),
            new("eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen", s(U)), new(" and after it", s(null)),
        ])
        { Alignment = alignment });

        var (_, tagged) = Save(Build);
        var (plainBytes, _) = Save(Build, PdfConformance.PdfA2u);

        var lines = LinkSupport.Links(plainBytes).GroupBy(l => (l.Y0, l.Y1))
            .Select(g => (X0: g.Min(l => l.X0), g.Key.Y0, X1: g.Max(l => l.X1), g.Key.Y1)).ToList();
        Assert.True(lines.Count >= 2);

        var annotation = Assert.Single(tagged.Annotations());
        var quads = tagged.QuadPoints(annotation);
        Assert.Equal(lines.Count * 8, quads.Length);
        for (var i = 0; i < lines.Count; i++)
        {
            var (x0, y0, x1, y1) = lines[i];
            double[] expected = [x0, y0, x1, y0, x1, y1, x0, y1];
            Assert.All(expected.Zip(quads.Skip(i * 8)), pair => Assert.Equal(pair.First, pair.Second, 4));
        }

        Assert.Equal(
            [quads.Where((_, i) => i % 2 == 0).Min(), quads.Where((_, i) => i % 2 == 1).Min(),
             quads.Where((_, i) => i % 2 == 0).Max(), quads.Where((_, i) => i % 2 == 1).Max()],
            tagged.Rect(annotation));
    }

    [Fact]
    public void ALeaderIsNotInsideAQuad()
    {
        var (bytes, read) = Save((d, s) => d.Add(new Paragraph([new("title", s(U)), new("\t", s(U)), new("12", s(U))])
        {
            TabStops = [new TabStop(300, TabAlignment.Right, TabLeader.Dots)],
        }));

        var quads = read.QuadPoints(Assert.Single(read.Annotations()));
        Assert.Equal(16, quads.Length);
        var (titleEnd, numberStart) = (quads[2], quads[8]);
        Assert.True(titleEnd < 80, $"title quad ends at {titleEnd}");
        Assert.True(numberStart > 280, $"number quad starts at {numberStart}");
        Assert.Contains(" d", LinkSupport.Content(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkOverAPageBreakIsOneElementAndOneAnnotationOnEachPage()
    {
        var (bytes, read) = Save((d, s) => d.Add(new Paragraph([new(string.Join(' ', Enumerable.Repeat("word", 150)), s(U))])));
        Assert.Equal(2, read.LinkElements().Count);
        Assert.Equal(2, read.Annotations().Count);
        var pages = Regex.Matches(Encoding.Latin1.GetString(bytes), @"/Annots \[(?<a>[^\]]*)\]");
        Assert.Equal(2, pages.Count);
        Assert.All(pages, m => Assert.Single(Regex.Matches(m.Groups["a"].Value, @"0 R")));
    }

    [Fact]
    public void EachOfTwoLinksHoldsTheObjectReferenceOfItsOwnAnnotation()
    {
        var (_, read) = Save((d, s) => d.Add(new Paragraph([new("one", s(U)), new(" and ", s(null)), new("two", s(U + "2"))])));

        var links = read.LinkElements();
        Assert.Equal(2, links.Count);
        foreach (var (link, uri) in links.Zip([U, U + "2"]))
        {
            var annotation = int.Parse(
                Assert.Single(read.Kids(link), k => k.StartsWith("obj:", StringComparison.Ordinal))[4..],
                CultureInfo.InvariantCulture);
            Assert.Contains($"/URI ({uri})", read[annotation], StringComparison.Ordinal);
            // One area is the rectangle alone.
            Assert.DoesNotContain("/QuadPoints", read[annotation], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ALinkToAnAnchorNamesItAsItsDestination()
    {
        var (_, read) = Save((d, s) =>
        {
            d.Add(new Paragraph("target", s(null)) { Anchor = "there" });
            d.Add(new Paragraph([new("go", new TextStyle { FontRef = s(null).FontRef, FontSize = 11, LinkAnchor = "there" })]));
        });

        Assert.Contains("/Dest (there)", read[Assert.Single(read.Annotations())], StringComparison.Ordinal);
    }

    [Fact]
    public void TheSpaceBeforeTheCutCountsAgainstTheLimitOfContents()
    {
        var (_, read) = Save((d, s) => d.Add(new Paragraph([new(new string('a', 16_381) + " b", s(U))])));

        Assert.Equal(new string('a', 16_381), read.Contents(read.Annotations()[0]));
    }

    [Fact]
    public void ALongDescriptionIsCutAtTheLimitOfContents()
    {
        var (_, read) = Save((d, s) => d.Add(new Paragraph([new(new string('a', 16_381) + "\U0001F600tail", s(U))])));
        var first = read.Annotations()[0];
        Assert.Equal(new string('a', 16_381), read.Contents(first));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2a)]
    public void WithoutTheUa1Claim_noLinkElementAndNoContentsIsWritten(PdfConformance claim)
    {
        var (_, read) = Save(Containers, claim);
        Assert.Empty(read.LinkElements());
        Assert.NotEmpty(read.Annotations());
        Assert.All(read.Annotations(), a => Assert.Null(read.Contents(a)));
    }

    [Theory]
    [InlineData("containers")]
    [InlineData("wrapped")]
    [InlineData("cells")]
    public void VeraPdfAcceptsTheFileThatHoldsTheLinks_andQpdfAndPopplerReadIt(string fixture)
    {
        Action<Document, Func<string?, TextStyle>> build = fixture == "containers"
            ? Containers
            : fixture == "cells" ? Cells
            : (d, s) => d.Add(new Paragraph([new("see ", s(null)), new(string.Join(' ', Enumerable.Repeat("word", 150)), s(U))])
            {
                Alignment = HorizontalAlignment.Justify,
            });
        var (bytes, read) = Save(build);

        // The construct is in the file.
        Assert.NotEmpty(read.LinkElements());
        Assert.Contains(read.Annotations(), a => fixture == "containers" || read.Quads(a) > 1);
        Assert.All(read.LinkElements(), l => Assert.Contains(read.Kids(l), k => k.StartsWith("obj:", StringComparison.Ordinal)));

        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));

        using var dir = new TempDir();
        var path = dir.Path("links.pdf");
        File.WriteAllBytes(path, bytes);
        if (!ExternalTool.TryRun("qpdf", ["--check", path], out var exit, out var stdout, out var stderr, out var timedOut))
            OracleGate.Unavailable("qpdf");
        Assert.False(timedOut);
        Assert.True(exit == 0, $"qpdf --check exit {exit}\n{stdout}\n{stderr}");

        var (plain, _) = Save(build, PdfConformance.PdfA2u);
        Assert.Equal(Text(dir, plain), Text(dir, bytes));
    }

    private static string Text(TempDir dir, byte[] pdf)
    {
        var path = dir.Path("text.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("pdftotext", ["-layout", path, "-"], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.True(exit == 0 && !timedOut, $"pdftotext exit {exit}, stderr: {stderr}");
        return text;
    }
}
