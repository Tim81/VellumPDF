// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A link in a table cell that pages split, under PDF/UA-1: a cut cell is one TH or TD with one P, and
/// each page's part of a link is a Link with its own annotation (#285, #550).
/// </summary>
public sealed class TableSplitLinkTests
{
    private const string Uri = "https://example.com/a";

    private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(i => "l" + i));

    // The first count from 2 up at which the table takes the pages asked for.
    private static (byte[] Bytes, TaggedLinkSupport Read) SaveOverPages(
        int pages, Action<TableElement, int, TextStyle, TextStyle> build)
    {
        for (var count = 2; count <= 80; count++)
        {
            using var doc = NewDocument(PdfConformance.PdfUA1);
            doc.PageSize = new PdfRectangle(0, 0, 300, 100);
            doc.Margins = new EdgeInsets(10);
            var font = doc.UseTrueTypeFont(DejaVuBytes);
            var plain = new TextStyle { FontRef = font, FontSize = 11 };
            var link = new TextStyle { FontRef = font, FontSize = 11, LinkUri = Uri };
            var table = new TableElement { DefaultCellStyle = plain }.SetColumnWidths(100, 100);
            build(table, count, plain, link);
            doc.Add(table);
            using var ms = new MemoryStream();
            doc.Save(ms);
            var bytes = ms.ToArray();
            if (PlacementLoopSupport.PageCount(bytes) == pages)
                return (bytes, new TaggedLinkSupport(bytes));
        }

        throw new InvalidOperationException($"No count gives {pages} pages.");
    }

    private static void EveryAnnotationHasItsLink(TaggedLinkSupport read) =>
        Assert.Equal(
            read.Annotations().Select(a => $"obj:{a}").Order(),
            read.LinkElements().SelectMany(l => read.Kids(l).Where(k => k.StartsWith("obj:", StringComparison.Ordinal))).Order());

    [Theory]
    [InlineData("string", 2)]
    [InlineData("string", 3)]
    [InlineData("run", 2)]
    [InlineData("run", 3)]
    public void ALinkedCellCutOverPages_isOneCellAndOneParagraph_withOneLinkPerPage(string form, int pages)
    {
        var (bytes, read) = SaveOverPages(pages, (table, count, _, link) => table.AddRow()
            .AddCell(form == "string" ? new Cell(Lines(count)) { Style = link } : new Cell([new(Lines(count), link)]))
            .AddCell("x"));

        var links = string.Join(",", Enumerable.Repeat("Link", pages));
        Assert.Equal([$"Table(TR(TD(P({links})),TD(P)))"], CaptionSupport.Subtrees(bytes, "Table"));
        Assert.Equal(pages, read.Annotations().Count);
        EveryAnnotationHasItsLink(read);
        // Each Link is on a page of its own.
        Assert.Equal(pages, read.LinkElements().Select(l => Regex.Match(read[l], @"/Pg (\d+) 0 R").Value).Distinct().Count());
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACutCellWithALinkOnOnePageOnly_keepsItsParagraph(bool linkFirst)
    {
        var (bytes, read) = SaveOverPages(2, (table, count, plain, link) => table.AddRow()
            .AddCell(linkFirst
                ? new Cell([new("link", link), new("\n" + Lines(count), plain)])
                : new Cell([new(Lines(count) + "\n", plain), new("link", link)]))
            .AddCell("x"));

        Assert.Equal(["Table(TR(TD(P(Link)),TD(P)))"], CaptionSupport.Subtrees(bytes, "Table"));
        var paragraph = Assert.Single(read.Elements("P"), p => read.Kids(p).Contains("Link"));
        var kids = read.Kids(paragraph);
        Assert.Equal("Link", linkFirst ? kids[0] : kids[^1]);
        Assert.Equal("mcid", linkFirst ? kids[^1] : kids[0]);
        Assert.Single(read.Annotations());
        EveryAnnotationHasItsLink(read);
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }

    // The linked cell ends on the first page of the cut row, and draws no line on the next.
    [Fact]
    public void AShortLinkedCellBesideACutOne_isOneCell()
    {
        var (bytes, read) = SaveOverPages(2, (table, count, _, link) => table.AddRow()
            .AddCell(Lines(count))
            .AddCell(new Cell("link") { Style = link }));

        Assert.Equal(["Table(TR(TD(P),TD(P(Link))))"], CaptionSupport.Subtrees(bytes, "Table"));
        Assert.Single(read.Annotations());
        EveryAnnotationHasItsLink(read);
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }

    [Fact]
    public void ALinkInARepeatedHeader_isALinkOnEveryPage()
    {
        var (bytes, read) = SaveOverPages(2, (table, count, _, link) =>
        {
            table.AddHeaderRow().AddCell(new Cell("head") { Style = link }).AddCell("h");
            for (var i = 0; i < count; i++)
                table.AddRow().AddCell("r").AddCell("s");
        });

        // Two header cells on each of the two pages.
        Assert.Equal(4, read.Elements("TH").Count);
        Assert.Equal(2, read.LinkElements().Count);
        Assert.Equal(2, read.Annotations().Count);
        EveryAnnotationHasItsLink(read);
        Assert.Empty(FailedRules(VeraPdf("ua1", bytes)));
    }
}
