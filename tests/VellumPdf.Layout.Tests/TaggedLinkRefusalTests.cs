// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What a PDF/UA-1 claim refuses of a link with no text and a blank LinkUri, which is decided while it
/// is drawn, and what it leaves alone.
/// </summary>
public sealed class TaggedLinkRefusalTests
{
    private static string Whole(string uri) =>
        $"The link to the URI \"{uri}\" has no text to describe it and its LinkUri is blank, and under a PDF/UA-1 claim " +
        "every link carries a description (ISO 14289-1, 7.18.5). This document cannot be saved again; build a new one " +
        "that gives the link text or a LinkUri that is not blank, or that has no claim.";

    private static TextStyle Linked(Document doc, string? uri) =>
        new() { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 11, LinkUri = uri };

    private static byte[] Save(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // A page that is not one of the document's takes no marked content of its structure, so a link
    // drawn there is not tagged.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageThatIsNotOneOfTheDocuments_isRefusedForALinkedParagraphAsForAPlainOne(bool anotherDocuments)
    {
        byte[] Make(string? uri)
        {
            using var pdf = new PdfDocument
            {
                Conformance = PdfConformance.PdfUA1,
                Language = "en-US",
                Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            };
            pdf.Info.Title = "t";
            var style = new TextStyle { FontRef = pdf.UseTrueTypeFont(DejaVuBytes), FontSize = 11, LinkUri = uri };
            var size = new PdfRectangle(0, 0, 300, 400);
            pdf.AddPage(size);
            using var other = new PdfDocument();
            var scratch = anotherDocuments ? other.AddPage(size) : new PdfPage(size);
            var box = new LayoutBox(0, 0, 300, 400);
            var renderer = new ParagraphRenderer(new Paragraph("measured", style));
            renderer.Layout(new LayoutContext(box));
            renderer.Draw(new DrawContext(new PdfCanvas(scratch), box, new RendererContext(scratch, pdf), pdf, scratch));
            using var ms = new MemoryStream();
            pdf.Save(ms);
            return ms.ToArray();
        }

        // The save refuses the paragraph's own element, which names a page that is not in the file
        // (#851), with a link as without one. The link adds no refusal of its own.
        var plain = Assert.Throws<InvalidOperationException>(() => Make(null)).Message;
        Assert.Contains(anotherDocuments ? "belongs to another document" : "belongs to no document", plain);
        Assert.Equal(plain, Assert.Throws<InvalidOperationException>(() => Make("https://example.com/a")).Message);
    }

    [Fact]
    public void TheRefusal_saysWhichUriWhyAndWhatToDo_andSpendsTheDocument()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Add(new Paragraph([new TextRun("\u00A0", Linked(doc, " "))]));

        Assert.Equal(Whole(" "), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
        doc.Conformance = PdfConformance.None;
        Assert.ThrowsAny<InvalidOperationException>(() => Save(doc));
    }

    // A linked tab past every stop is drawn as a space, with nothing to describe.
    [Fact]
    public void ALinkedTabPastEveryStopWithABlankUri_isRefusedAtDrawAndSpendsTheDocument()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Add(new Paragraph([new TextRun("\t\t\t", Linked(doc, ""))]) { TabStops = [new TabStop(1)] });

        Assert.Equal(Whole(""), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    // Plain spaces that are linked draw nothing to describe, and save as they did.
    [Fact]
    public void LinkedSpacesWithABlankUri_areNotRefused()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var plain = Linked(doc, null);
        doc.Add(new Paragraph([new("a", plain), new("   ", Linked(doc, " ")), new("b", plain)]));

        Assert.Empty(new TaggedLinkSupport(Save(doc)).Annotations());
    }

    // Text between two links of one URI ends the first, so the second's words do not describe it.
    [Fact]
    public void ABlankLinkBeforeADescribedOneOfTheSameUri_isRefused()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, " ");
        doc.Add(new Paragraph([new("\u00A0", blank), new(" mid ", Linked(doc, null)), new("word", blank)]));

        Assert.Equal(Whole(" "), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    private static ListItem ThirdLevel(ListItem third) =>
        new ListItem("first").AddChild(new ListItem("second").AddChild(third));

    // Below the second level nothing is drawn unless the document says so, and what is not drawn
    // writes no annotation.
    [Theory]
    [InlineData(false, "text")]
    [InlineData(false, "runs")]
    [InlineData(true, "text")]
    [InlineData(true, "runs")]
    public void ABlankLinkBelowTheSecondLevel_isRefusedOnlyWhereItIsDrawn(bool drawn, string kind) =>
        BlankThirdLevel(drawn, kind);

    [Fact]
    public void ABlankMarkerBelowTheSecondLevel_isRefusedAsItIsDrawn() => BlankThirdLevel(true, "empty");

    private static void BlankThirdLevel(bool drawn, string kind)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.DrawNestedListLevels = drawn;
        var blank = Linked(doc, " ");
        var third = kind switch
        {
            "text" => new ListItem("\u00A0", blank),
            "empty" => new ListItem("", blank),
            _ => new ListItem([new TextRun("\u00A0", blank)]),
        };
        doc.Add(new ListElement { DefaultStyle = Linked(doc, null) }.Add(ThirdLevel(third)));

        if (!drawn)
        {
            Save(doc);
            return;
        }

        Assert.Equal(Whole(" "), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    [Theory]
    [InlineData("empty item", " ")]
    [InlineData("empty item", "")]
    [InlineData("no-break space item", " ")]
    [InlineData("empty runs under a linked item style", "")]
    [InlineData("an empty item under the list's linked style", " ")]
    [InlineData("an empty nested item", " ")]
    [InlineData("paragraph", " ")]
    [InlineData("heading", " ")]
    [InlineData("caption", " ")]
    [InlineData("table caption", " ")]
    [InlineData("image caption", " ")]
    [InlineData("note", " ")]
    [InlineData("anchored", " ")]
    public void ABlankLinkWithABlankUri_isRefused(string where, string uri)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, uri);
        var plain = Linked(doc, null);
        const string Space = "\u00A0";
        // A caption takes no text that is white space alone, so each block holds a word besides.
        TextRun[] Runs() => [new(Space, blank), new(" x", plain)];
        switch (where)
        {
            case "empty item": doc.Add(new ListElement().Add(new ListItem("", blank))); break;
            case "no-break space item": doc.Add(new ListElement().Add(new ListItem(Space, blank))); break;
            case "empty runs under a linked item style":
                doc.Add(new ListElement().Add(new ListItem([new TextRun("", plain)]) { Style = blank }));
                break;
            case "an empty item under the list's linked style":
                doc.Add(new ListElement { DefaultStyle = blank }.Add(new ListItem("")).Add(new ListItem("x")));
                break;
            case "an empty nested item":
                doc.Add(new ListElement().Add(new ListItem("first").AddChild(new ListItem("", blank))));
                break;
            case "paragraph": doc.Add(new Paragraph(Runs())); break;
            case "heading": doc.Add(new Heading(Runs()) { Level = 0 }); break;
            case "caption": doc.Add(new ListElement { Caption = new Caption(Runs()) }.Add(new ListItem("x"))); break;
            case "table caption":
                var table = new TableElement { Caption = new Caption(Runs()) };
                table.AddRow().AddCell("x");
                doc.Add(table);
                break;
            case "image caption":
                doc.Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
                {
                    Width = 40,
                    AltText = "picture",
                    Caption = new Caption(Runs()),
                });
                break;
            case "note": doc.Add(new NoteBlock().Add(new Paragraph(Runs()))); break;
            case "anchored": doc.Add(new AnchoredBlock(150).Add(new Paragraph(Runs()))); break;
        }

        Assert.Equal(Whole(uri), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    // A renderer built to start partway draws nothing before its start.
    [Theory]
    [InlineData("list")]
    [InlineData("paragraph")]
    public void ABlankLinkBeforeTheStartOfARenderer_isNotRefused(string kind)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, " ");
        var plain = Linked(doc, null);
        doc.Add(kind == "list"
            ? new ListRenderer(new ListElement().Add(new ListItem("\u00A0", blank)).Add(new ListItem("x", plain)), 1)
            : new ParagraphRenderer(new Paragraph([new("\u00A0", blank), new("\nx", plain)]), 1));

        Save(doc);
    }

    // What a document does not draw is refused nowhere: the file is the one without the link.
    [Theory]
    [InlineData("list caption before the start")]
    [InlineData("table caption before the start")]
    [InlineData("third level, two levels drawn for a renderer of yours, empty item")]
    [InlineData("third level, two levels drawn for a renderer of yours, runs")]
    [InlineData("third level of an entry before the start")]
    public void ABlankLinkThatIsNotDrawn_leavesTheFileAsWithoutIt(string where)
    {
        byte[] Make(string? uri)
        {
            using var doc = NewDocument(PdfConformance.PdfUA1);
            doc.Info.Title = "t";
            doc.DrawNestedListLevels = true;
            var plain = Linked(doc, null);
            var link = Linked(doc, uri);
            TextRun[] Caption() => [new("\u00A0", link), new(" cap", plain)];
            ListElement List(ListItem third) =>
                new ListElement { DefaultStyle = plain }.Add(ThirdLevel(third)).Add(new ListItem("drawn"))
                    .Add(new ListItem("drawn")).Add(new ListItem("drawn"));
            switch (where)
            {
                case "list caption before the start":
                    doc.Add(new ListRenderer(
                        new ListElement { DefaultStyle = plain, Caption = new Caption(Caption()) }.Add("a").Add("b"), 1));
                    break;
                case "table caption before the start":
                    var table = new TableElement { Caption = new Caption(Caption()) };
                    for (var i = 0; i < 3; i++) table.AddRow().AddCell(new Cell([new TextRun("cell", plain)]));
                    doc.Add(new TableRenderer(table, 1));
                    break;
                case "third level, two levels drawn for a renderer of yours, empty item":
                    doc.Add(new Hider(new ParagraphRenderer(new Paragraph("custom", plain))));
                    doc.Add(List(new ListItem("", link)));
                    break;
                case "third level, two levels drawn for a renderer of yours, runs":
                    doc.Add(new Hider(new ParagraphRenderer(new Paragraph("custom", plain))));
                    doc.Add(List(new ListItem([new TextRun("\u00A0", link)])));
                    break;
                default:
                    doc.Add(new ListRenderer(List(new ListItem("", link)), 3));
                    break;
            }

            return Save(doc);
        }

        Assert.Equal(
            PlacementLoopSupport.NormalisedSha256(Make(null)), PlacementLoopSupport.NormalisedSha256(Make(" ")));
    }

    // A piece that does not end a link leaves the text on both sides in one description.
    [Theory]
    [InlineData("\u200B", null, "abc\u200B")] // a piece without a link stays inside it
    [InlineData("", "https://example.com/a", "abc")]
    [InlineData(" ", "https://example.com/a", "abc")]
    public void APieceThatDoesNotEndABlankUriLink_letsItsTextDescribeTheRest(string middle, string? uri, string contents)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, "");
        doc.Add(new Paragraph([new("abc", blank), new(middle, Linked(doc, uri)), new("\u00A0", blank)]));

        var read = new TaggedLinkSupport(Save(doc));
        Assert.Equal(contents, read.Contents(Assert.Single(read.Annotations())));
    }

    [Fact]
    public void AControlCharacterWithAGlyphEndsALink_andLeavesTheTwoPartsBlank()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, "");
        doc.Add(new Paragraph([new("abc", blank), new("\u0001", Linked(doc, null)), new("\u00A0", blank)]));

        Assert.Equal(Whole(""), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    [Fact]
    public void ABlankLinkWhollyOutsideThePage_isSavedUntagged()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Add(new Paragraph([new("\u00A0", Linked(doc, " "))]) { Margins = new EdgeInsets(0, 0, 0, -2000) });

        var read = new TaggedLinkSupport(Save(doc));
        var annotation = read[Assert.Single(read.Annotations())];

        Assert.Contains("/URI ( )", annotation, StringComparison.Ordinal);
        Assert.DoesNotContain("/StructParent", annotation, StringComparison.Ordinal);
        Assert.Empty(read.LinkElements());
    }

    [Fact]
    public void ABlankLinkBesideTextOnAJustifiedLineIsRefused()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var plain = Linked(doc, null);
        var rest = " " + string.Join(' ', Enumerable.Repeat("word", 80));
        doc.Add(new Paragraph([new("one two ", plain), new("\u00A0", Linked(doc, " ")), new(rest, plain)])
        {
            Alignment = HorizontalAlignment.Justify,
        });

        Assert.Equal(Whole(" "), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    // A caller that catches the refusal can still save its own document, so nothing may stay open.
    [Theory]
    [InlineData("paragraph")]
    [InlineData("cell")]
    [InlineData("cut word")]
    [InlineData("cut word, justified")]
    [InlineData("cut word, cell")]
    public void ARefusedBlankLinkLeavesNoMarkedContentOpen(string where)
    {
        using var pdf = new PdfDocument { Conformance = PdfConformance.PdfUA1, Language = "en-US" };
        pdf.Info.Title = "t";
        var style = new TextStyle { FontRef = pdf.UseTrueTypeFont(DejaVuBytes), FontSize = 11, LinkUri = " " };
        var page = pdf.AddPage(new PdfRectangle(0, 0, 300, 400));
        var box = new LayoutBox(0, 0, 300, 400);
        IRenderer renderer;
        if (where == "cell")
        {
            var table = new TableElement();
            table.SetColumnWidths(100);
            table.AddRow().AddCell(new Cell([new("\u00A0", style)]));
            renderer = new TableRenderer(table);
        }
        else if (where == "paragraph")
        {
            renderer = new ParagraphRenderer(new Paragraph([new("\u00A0", style)]));
        }
        else if (where == "cut word, cell")
        {
            // A cell is refused at the first line of the word, before the word's Span opens.
            var table = new TableElement();
            table.SetColumnWidths(100);
            table.AddRow().AddCell(new Cell([new(new string('\u00A0', 200), style)]));
            renderer = new TableRenderer(table);
        }
        else
        {
            // A word of no-break spaces wider than the box, so that its Span is open when the link is refused.
            var word = new Paragraph([new(new string('\u00A0', 200), style)])
            {
                Alignment = where == "cut word" ? HorizontalAlignment.Left : HorizontalAlignment.Justify,
            };
            renderer = new ParagraphRenderer(word);
        }

        renderer.Layout(new LayoutContext(box));
        var canvas = new PdfCanvas(page);
        Assert.Throws<InvalidOperationException>(() => renderer.Draw(
            new DrawContext(canvas, box, new RendererContext(page, pdf), pdf, page)));

        // The caller goes on: without Finish the page has no content, and there is nothing to read.
        canvas.Finish();
        using var ms = new MemoryStream();
        pdf.Save(ms);
        // The page content only: the bytes of the font program could hold these words by chance.
        var content = string.Join('\n', TaggedLinkSupport.Streams(ms.ToArray()).Where(c => c.Contains("/MCID", StringComparison.Ordinal)));
        int Count(string operators) => System.Text.RegularExpressions.Regex.Matches(content, $@"\b({operators})\b").Count;

        Assert.NotEqual(0, Count("BDC"));
        Assert.Equal(Count("BDC|BMC"), Count("EMC"));
        Assert.NotEqual(0, Count("BT"));
        Assert.Equal(Count("BT"), Count("ET"));
    }

    // A link drawn before the refusal is registered on the page and its Link element is not in the tree: the
    // table and the paragraph are registered after their last link. A renderer that catches the refusal and
    // lets the save go on meets the Kernel's refusal of that link (#745).
    [Theory]
    [InlineData("table", "has no text to describe it")]
    [InlineData("paragraph", "which no element of this document holds")]
    public void ACaughtRefusalLeavesNoLinkThatASaveWritesWithoutItsElement(string where, string first)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var font = doc.UseTrueTypeFont(DejaVuBytes);
        var good = new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.com/a" };
        IRenderer renderer;
        if (where == "table")
        {
            var table = new TableElement();
            table.SetColumnWidths(100, 100);
            var row = table.AddRow();
            row.AddCell(new Cell([new("go", good)]));
            row.AddCell(new Cell([new("\u00A0", new TextStyle { FontRef = font, FontSize = 11, LinkUri = " " })]));
            renderer = new TableRenderer(table);
        }
        else
        {
            var nowhere = new TextStyle { FontRef = font, FontSize = 11, LinkAnchor = "nowhere" };
            renderer = new ParagraphRenderer(new Paragraph([new("go", good), new(" there", nowhere)]));
        }

        var catches = new Catches(renderer);
        doc.Add(catches);
        using var ms = new MemoryStream();

        var refused = Assert.Throws<InvalidOperationException>(() => doc.Save(ms));

        Assert.Contains(first, Assert.IsType<InvalidOperationException>(catches.Caught).Message, StringComparison.Ordinal);
        Assert.StartsWith("The link to the URI 'https://example.com/a' on page 1, rectangle ", refused.Message, StringComparison.Ordinal);
        Assert.Contains("is not referenced by a Link element in the structure tree", refused.Message, StringComparison.Ordinal);
        Assert.Equal(0, ms.Length);
    }

    private sealed class Catches(IRenderer inner) : IRenderer
    {
        public InvalidOperationException? Caught { get; private set; }

        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx)
        {
            try
            {
                inner.Draw(ctx);
            }
            catch (InvalidOperationException e)
            {
                Caught = e;
            }
        }
    }

    // A surrogate pair cut over two runs of one style is measured by the wrap as one character, so
    // no run may be measured on its own.
    [Theory]
    [InlineData(" ")]
    [InlineData("\n")]
    public void ACutSurrogatePairAfterABlankLink_savesAsWithoutTheLink(string linked)
    {
        byte[] Make(string? uri)
        {
            using var doc = NewDocument(PdfConformance.PdfUA1);
            var plain = Linked(doc, null);
            doc.Add(new Paragraph([new("a", plain), new(linked, Linked(doc, uri)), new("\uD835", plain), new("\uDD38", plain)]));
            return Save(doc);
        }

        Assert.Equal(
            PlacementLoopSupport.NormalisedSha256(Make(null)), PlacementLoopSupport.NormalisedSha256(Make("")));
    }

    [Fact]
    public void ACutSurrogatePairInABlankLink_saves()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, "");
        doc.Add(new Paragraph([new("\uD835", blank), new("\uDD38", blank)]));

        Assert.Single(new TaggedLinkSupport(Save(doc)).Annotations());
    }

    // The link adds no character to the font's subset: the line feed is drawn by neither file.
    [Fact]
    public void ALineFeedInABlankUriLink_addsNothingToTheFont()
    {
        byte[] Make(string? uri)
        {
            using var doc = NewDocument(PdfConformance.PdfUA1);
            doc.Add(new Paragraph([new TextRun("one\ntwo", Linked(doc, uri))]));
            return Save(doc);
        }

        static string FontProgram(byte[] pdf)
        {
            var text = System.Text.Encoding.Latin1.GetString(pdf);
            var at = text.IndexOf("/Length1 ", StringComparison.Ordinal);
            var from = text.IndexOf("stream\n", at, StringComparison.Ordinal) + "stream\n".Length;
            return text[from..text.IndexOf("endstream", from, StringComparison.Ordinal)];
        }

        Assert.Equal(FontProgram(Make(null)), FontProgram(Make("")));
    }

    // A list on a page too narrow for its child item, beside a renderer of yours: the item is not
    // drawn, so its blank link refuses nothing.
    [Fact]
    public void ABlankLinkOfAnItemTooNarrowToBeDrawn_isNotRefused()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.PageSize = new PdfRectangle(0, 0, 70, 400);
        doc.Margins = new EdgeInsets(20);
        var plain = Linked(doc, null);
        doc.Add(new ListElement { DefaultStyle = plain }
            .Add(new ListItem("x").AddChild(new ListItem([new TextRun("\u00A0", Linked(doc, " "))]))));
        doc.Add(new Hider(new ParagraphRenderer(new Paragraph("custom", plain))));

        Assert.Empty(new TaggedLinkSupport(Save(doc)).Annotations());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ABlankMarkerWithNoSize_isNotRefused(double size)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var style = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = size, LinkUri = " " };
        doc.Add(new ListElement().Add(new ListItem("", style)));

        Assert.Empty(new TaggedLinkSupport(Save(doc)).Annotations());
    }

    // A list with no marker (#302) has no marker link: an item that draws nothing has no link at
    // all, and a linked item has the one of its text.
    [Theory]
    [InlineData("", " ", 0)]
    [InlineData("", "", 0)]
    [InlineData("", "https://example.com/a", 0)]
    [InlineData("item", "https://example.com/a", 1)]
    public void AListWithNoMarkerLinksOnlyTheTextOfAnItem(string item, string uri, int links)
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var link = Linked(doc, uri);
        doc.Add(new ListElement(ListStyle.UnorderedNone) { DefaultStyle = Linked(doc, null) }.Add(new ListItem(item, link)));

        var read = new TaggedLinkSupport(Save(doc));
        Assert.Equal(links, read.Annotations().Count);
        Assert.Equal(links, read.LinkElements().Count);
    }

    [Fact]
    public void ABlankLinkOnTheTextOfAnItemWithNoMarker_isRefused()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var blank = Linked(doc, " ");
        doc.Add(new ListElement(ListStyle.UnorderedNone).Add(new ListItem("\u00A0", blank)));

        Assert.Equal(Whole(" "), Assert.Throws<InvalidOperationException>(() => Save(doc)).Message);
    }

    // A piece of no link that holds a no-break space is a space in a marker's description.
    [Fact]
    public void AWordWithNoBreakSpacesBetweenTwoPartsOfAMarkersDescription_isASpaceInIt()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        var link = Linked(doc, "https://example.com/a");
        doc.Add(new ListElement().Add(new ListItem(
            [new("Figure", link), new("\u00A0no.\u00A0", Linked(doc, null)), new("3", link)])
        { Style = link }));

        var read = new TaggedLinkSupport(Save(doc));
        Assert.Contains("Figure 3", read.Annotations().Select(a => read.Contents(a)));
    }

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext ctx) => inner.Draw(ctx);
    }

    // A run with no style has its own refusal, which stays the one raised.
    [Fact]
    public void ARunWithNoStyleBehindABlankLink_keepsItsRefusal()
    {
        using var doc = NewDocument(PdfConformance.PdfUA1);
        doc.Add(new Paragraph([new TextRun("\u00A0", Linked(doc, "")), new TextRun("x", null!)]));

        Assert.Throws<ArgumentNullException>(() => Save(doc));
    }
}
