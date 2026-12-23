// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// Where the pieces of a tagged link and the text around it stand in the structure (ISO 14289-1,
/// 7.2, logical reading order), and the language and description of a list marker's link.
/// </summary>
public sealed class TaggedLinkOrderTests
{
    private const string U = "https://example.com/a";

    // /Lang nl as the structure tree writes a language: UTF-16BE behind a byte order mark.
    private const string Dutch = "/Lang (\u00FE\u00FF\0n\0l)";

    private static TaggedLinkSupport Save(Action<Document, Func<string?, TextStyle>> build, double height = 300) =>
        SaveWithBytes(build, height).Read;

    private static (byte[] Bytes, TaggedLinkSupport Read) SaveWithBytes(
        Action<Document, Func<string?, TextStyle>> build, double height)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, 360, height);
        doc.Margins = new EdgeInsets(20);
        var font = doc.UseTrueTypeFont(DejaVuBytes);

        // A new instance at each call, so that two runs of one target stay two styled pieces.
        build(doc, uri => new TextStyle { FontRef = font, FontSize = 11, LinkUri = uri });
        using var ms = new MemoryStream();
        doc.Save(ms);
        return (ms.ToArray(), new TaggedLinkSupport(ms.ToArray()));
    }

    // The elements that hold a link, each as its kids.
    private static List<List<string>> Parents(TaggedLinkSupport read) =>
        [.. read.Elements("P").Select(read.Kids).Where(k => k.Contains("Link"))];

    [Theory]
    [InlineData("\u00A0", null)] // no-break space, not linked
    [InlineData("\u200B", null)] // zero width space, not linked
    [InlineData("\u200B", U)] // zero width space, a styled piece of the link
    [InlineData("\u0301", U)] // combining accent, a styled piece of the link
    [InlineData("\u00AD", U)] // soft hyphen, a styled piece of the link
    [InlineData("\t", null)] // tab, not linked
    public void APieceInTheMiddleOfALink_staysInItsSequenceAtItsPlace(string middle, string? uri)
    {
        var read = Save((d, s) => d.Add(new Paragraph(
            [new("a ", s(null)), new("cafe", s(U)), new(middle, s(uri)), new("s", s(U)), new(" z", s(null))])));

        var link = Assert.Single(read.LinkElements());
        var annotation = Assert.Single(read.Annotations());
        Assert.Equal(["mcid", "obj:" + annotation], read.Kids(link));
        Assert.Equal(["mcid", "Link", "mcid"], Assert.Single(Parents(read)));
    }

    [Theory]
    [InlineData("one\n", "\u200B", "two")] // the piece opens the second line
    [InlineData("one", "\u200B", "\ntwo")] // the piece ends the first line
    public void APieceAtALineBreakInsideALink_staysInItsSequence(string before, string middle, string after)
    {
        var read = Save((d, s) => d.Add(new Paragraph(
            [new("a ", s(null)), new(before, s(U)), new(middle, s(null)), new(after, s(U)), new(" z", s(null))])));

        var link = Assert.Single(read.LinkElements());
        Assert.Equal(["mcid", "obj:" + Assert.Single(read.Annotations())], read.Kids(link));
        Assert.Equal(["mcid", "Link", "mcid"], Assert.Single(Parents(read)));
    }

    [Theory]
    [InlineData("one\n", "two")] // the piece opens the second page
    [InlineData("one", "\ntwo")] // the piece ends the first page
    public void APieceAtAPageBreakInsideALink_keepsTheOrderOnBothPages(string before, string after)
    {
        // The page holds one line.
        var read = Save(
            (d, s) => d.Add(new Paragraph([new(before, s(U)), new("\u200B", s(null)), new(after, s(U))])),
            height: 56);

        var links = read.LinkElements();
        Assert.Equal(2, links.Count);
        Assert.Equal(2, read.Annotations().Count);
        Assert.All(links, l => Assert.Equal(["mcid", "obj"], read.Kids(l).Select(k => k.Split(':')[0])));
        var parents = Parents(read);
        Assert.Equal(2, parents.Count);

        // A piece that no link of its page stands before is the paragraph's own, ahead of the Link.
        Assert.Equal(["Link"], parents[0]);
        Assert.Equal(before.EndsWith('\n') ? ["mcid", "Link"] : ["Link"], parents[1]);
    }

    // A soft hyphen is drawn here with the width of its glyph, so it is visible text too.
    [Theory]
    [InlineData(" or ")]
    [InlineData("\u00AD")]
    public void VisibleTextInTheMiddle_stillEndsTheLink(string middle)
    {
        var read = Save((d, s) => d.Add(new Paragraph([new("one", s(U)), new(middle, s(null)), new("two", s(U))])));

        Assert.Equal(2, read.Annotations().Count);
        Assert.Equal(["Link", "mcid", "Link"], Assert.Single(Parents(read)));
    }

    [Fact]
    public void APieceAfterTheLastPartOfALink_staysOutside()
    {
        var (bytes, read) = SaveWithBytes(
            (d, s) => d.Add(new Paragraph([new("one", s(U)), new("\u00A0", s(null)), new("z", s(null))])), 300);

        Assert.Equal(["Link", "mcid"], Assert.Single(Parents(read)));
        // The second sequence: the no-break space, "z" and the space that ends the line (#588).
        Assert.Equal([("Link", 3), ("P", 3)], GlyphsShown(bytes));
    }

    // Each marked-content sequence of the page with the number of glyphs it shows.
    private static List<(string Tag, int Glyphs)> GlyphsShown(byte[] pdf) =>
        [.. Regex.Matches(LinkSupport.Content(pdf), @"/(?<tag>\w+) <<[^>]*?/MCID \d+[^>]*>> BDC(?<body>.*?)EMC", RegexOptions.Singleline)
            .Select(m => (m.Groups["tag"].Value,
                Regex.Matches(m.Groups["body"].Value, @"<(?<hex>[0-9A-Fa-f]+)>").Sum(h => h.Groups["hex"].Length / 4)))];

    [Fact]
    public void ALinkedParagraphKeepsItsLanguage()
    {
        var read = Save((d, s) => d.Add(new Paragraph([new("een ", s(null)), new("link", s(U))]) { Language = "nl" }));

        var paragraph = Assert.Single(read.Elements("P"), p => read.Kids(p).Contains("Link"));
        Assert.Contains(Dutch, read[paragraph]);
    }

    [Theory]
    [InlineData("nl")]
    [InlineData(null)]
    public void TheLinkOfAListMarker_hasTheLanguageOfItsItem(string? language)
    {
        var read = Save((d, s) => d.Add(new ListElement().Add(new ListItem("een hele zin", s(U)) { Language = language })));

        var label = Assert.Single(read.Elements("Lbl"));
        var paragraph = Assert.Single(read.Elements("P"), p => read[p].Contains($"/P {label} 0 R", StringComparison.Ordinal));
        var marker = Assert.Single(read.LinkElements(), l => read[l].Contains($"/P {paragraph} 0 R", StringComparison.Ordinal));
        if (language is null)
            Assert.DoesNotContain("/Lang", read[marker]);
        else
            Assert.Contains(Dutch, read[marker]);
    }

    [Fact]
    public void TheLinkOfANestedMarker_hasTheLanguageOfItsOwnItem()
    {
        var read = Save((d, s) =>
        {
            var parent = new ListItem("parent");
            parent.AddChild(new ListItem("kind", s(U)) { Language = "nl" });
            d.Add(new ListElement().Add(parent));
        });

        // The marker's link and the text's.
        Assert.Equal(2, read.LinkElements().Count);
        Assert.All(read.LinkElements(), l => Assert.Contains(Dutch, read[l], StringComparison.Ordinal));
    }

    // The words of the linked parts keep a space where the text has one between them, and only there.
    [Fact]
    public void TheDescriptionOfAMarkerTakesNoSpaceFromTheUnlinkedPartsItSkips()
    {
        var read = Save((d, s) => d.Add(new ListElement().Add(new ListItem(
            [new("un", s(U)), new("xx", s(null)), new("able", s(U)), new(" y", s(null)), new("z", s(U))])
        { Style = s(U) })));

        Assert.Equal("unable z", read.Contents(read.Annotations()[0]));
    }

    // A no-break space without a link stands for a space in the marker's description, as in the text's.
    [Fact]
    public void TheDescriptionOfAMarkerKeepsANoBreakSpaceItSkips()
    {
        var read = Save((d, s) => d.Add(new ListElement().Add(new ListItem(
            [new("Figure", s(U)), new("\u00A0", s(null)), new("3", s(U))])
        { Style = s(U) })));

        Assert.Equal(2, read.Annotations().Count);
        Assert.All(read.Annotations(), a => Assert.Equal("Figure 3", read.Contents(a)));
    }

    // A blank link is refused while it is drawn, here inside a renderer of the caller's.
    [Fact]
    public void ARefusalAfterLayoutNamesTheLinkAndSaysThatTheDocumentIsSpent()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Save((d, s) =>
            d.Add(new Hider(new ParagraphRenderer(new Paragraph([new("a ", s(null)), new("\u00A0", s(" ")), new(" b", s(null))]))))));

        Assert.Equal(
            "The link to the URI \" \" has no text to describe it and its LinkUri is blank, and under a PDF/UA-1 claim " +
            "every link carries a description (ISO 14289-1, 7.18.5). This document cannot be saved again; build a new " +
            "one that gives the link text or a LinkUri that is not blank, or that has no claim.",
            error.Message);
    }

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }
}
