// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.AnchoredBlockSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The anchored block: where it is drawn, that it takes no space, which page it lands on, what the
/// save refuses and how it is tagged. Expected positions are worked out from the page (300 x 400,
/// margin 20) and the block's own values, and the text baseline is taken from the same paragraph
/// laid out in the flow, so a number is never copied from the output under test.
/// </summary>
public sealed class AnchoredBlockTests
{
    // The baseline of the first line of a two-line Courier 10 paragraph, measured from its top,
    // read from the paragraph in the flow with the content area's top at 20: the paragraph's own
    // top is 20 and its first baseline is at PDF y 400 - 20 - Ascent.
    private static (double Ascent, double Line) Metrics()
    {
        using var doc = Page();
        doc.Add(new Paragraph("AA\nBB", Courier10));
        var text = TextAt(PageContents(Save(doc))[0]);
        return (400 - 20 - text[0].Y, text[0].Y - text[1].Y);
    }

    private static AnchoredBlock TwoLines(
        AnchorPosition position, AnchorFrame frame, double x = 0, double y = 0) =>
        new AnchoredBlock(100) { Position = position, RelativeTo = frame, OffsetX = x, OffsetY = y }
            .Add(new Paragraph("AA\nBB", Courier10));

    // ── Geometry ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Each of the nine positions, against the page and against the content area, puts the box where
    /// the page's numbers say. The block is 100 wide and two 12 pt lines (24 pt) tall, the offsets
    /// are 7 and 9. The text starts at the box's left edge and the first baseline is the metric below
    /// the box's top.
    /// </summary>
    [Theory]
    [InlineData(AnchorPosition.TopLeft, AnchorFrame.Page, 7, 9)]
    [InlineData(AnchorPosition.TopCenter, AnchorFrame.Page, 100, 9)]
    [InlineData(AnchorPosition.TopRight, AnchorFrame.Page, 193, 9)]
    [InlineData(AnchorPosition.MiddleLeft, AnchorFrame.Page, 7, 188)]
    [InlineData(AnchorPosition.Center, AnchorFrame.Page, 100, 188)]
    [InlineData(AnchorPosition.MiddleRight, AnchorFrame.Page, 193, 188)]
    [InlineData(AnchorPosition.BottomLeft, AnchorFrame.Page, 7, 367)]
    [InlineData(AnchorPosition.BottomCenter, AnchorFrame.Page, 100, 367)]
    [InlineData(AnchorPosition.BottomRight, AnchorFrame.Page, 193, 367)]
    [InlineData(AnchorPosition.TopLeft, AnchorFrame.ContentArea, 27, 29)]
    [InlineData(AnchorPosition.TopCenter, AnchorFrame.ContentArea, 100, 29)]
    [InlineData(AnchorPosition.TopRight, AnchorFrame.ContentArea, 173, 29)]
    [InlineData(AnchorPosition.MiddleLeft, AnchorFrame.ContentArea, 27, 188)]
    [InlineData(AnchorPosition.Center, AnchorFrame.ContentArea, 100, 188)]
    [InlineData(AnchorPosition.MiddleRight, AnchorFrame.ContentArea, 173, 188)]
    [InlineData(AnchorPosition.BottomLeft, AnchorFrame.ContentArea, 27, 347)]
    [InlineData(AnchorPosition.BottomCenter, AnchorFrame.ContentArea, 100, 347)]
    [InlineData(AnchorPosition.BottomRight, AnchorFrame.ContentArea, 173, 347)]
    public void EachPositionPutsTheBoxWhereThePagesNumbersSayAndTheTextInsideIt(
        AnchorPosition position, AnchorFrame frame, double left, double top)
    {
        var (ascent, line) = Metrics();
        using var doc = Page();
        doc.Add(TwoLines(position, frame, 7, 9));

        var text = TextAt(Assert.Single(PageContents(Save(doc))));

        Assert.Equal(["AA", "BB"], text.Select(t => t.Text));
        Assert.Equal(left, text[0].X, 5);
        Assert.Equal(left, text[1].X, 5);
        Assert.Equal(400 - top - ascent, text[0].Y, 5);
        Assert.Equal(line, text[0].Y - text[1].Y, 5);
    }

    /// <summary>
    /// Several elements stack in the block's width, and the gap after one is the space between it
    /// and the next. The gap after the last is not part of the box, so a bottom position ends at its
    /// offset with the last line, not the gap.
    /// </summary>
    [Fact]
    public void ElementsStackWithTheirGapAndTheLastGapIsNotPartOfTheBox()
    {
        var (ascent, line) = Metrics();
        using var doc = Page();
        doc.Add(new AnchoredBlock(100) { Position = AnchorPosition.BottomLeft, OffsetY = 10 }
            .Add(new Paragraph("AA", Courier10) { SpaceAfter = 5 })
            .Add(new Paragraph("BB", Courier10) { SpaceAfter = 50 }));

        var text = TextAt(Assert.Single(PageContents(Save(doc))));

        // Two lines of 12 and a gap of 5 make 29; the box ends 10 above the page's bottom.
        var top = 400 - 10 - 29;
        Assert.Equal(400 - top - ascent, text[0].Y, 5);
        Assert.Equal(400 - top - 12 - 5 - ascent, text[1].Y, 5);
        Assert.Equal(12, line, 5);
    }

    /// <summary>
    /// The block takes no space (B1): every flow element is where it is without the block, on the
    /// same page, with and without a gap after the elements around it. The expected positions are
    /// those of the document without the block.
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(7.0)]
    public void TheBlockTakesNoSpaceSoEveryFlowElementIsWhereItIsWithoutIt(double gap)
    {
        static Document Build(bool withBlock, double gap)
        {
            var doc = Page();
            doc.Add(new Paragraph("P1", Courier10) { SpaceAfter = gap });
            if (withBlock) doc.Add(Block("ZZ", x: 10, y: 10));
            doc.Add(Fill(40, gap));
            if (withBlock) doc.Add(Block("YY", position: AnchorPosition.BottomRight, x: 10, y: 10));
            doc.Add(new Paragraph("P2", Courier10));
            return doc;
        }

        using var without = Build(false, gap);
        using var with = Build(true, gap);
        var expected = PageContents(Save(without)).Select(TextAt).ToList();
        var actual = PageContents(Save(with))
            .Select(p => TextAt(p).Where(t => t.Text is not ("ZZ" or "YY")).ToList()).ToList();

        Assert.Equal(expected.Count, actual.Count);
        for (var page = 0; page < expected.Count; page++)
            Assert.Equal(expected[page], actual[page]);
        Assert.True(expected.Count >= 2, "the fixture must reach a second page");
    }

    /// <summary>
    /// The title page of a manual: four blocks at measured positions, with no top margin on any
    /// element, and a colophon on the next page. Page count, the page of each block, and each
    /// block's top-left equal the edge plus the offset.
    /// </summary>
    [Fact]
    public void ATitlePageAndAColophonAreBuiltFromBlocksWithoutTopMargins()
    {
        var (ascent, _) = Metrics();
        using var doc = Page();
        doc.Add(new AnchoredBlock(260) { RelativeTo = AnchorFrame.ContentArea, OffsetY = 120 }
            .Add(new Paragraph("TITLE", Courier10))
            .Add(new Paragraph("Name", Courier10)));
        doc.Add(new AnchoredBlock(260) { RelativeTo = AnchorFrame.ContentArea, Position = AnchorPosition.BottomLeft, OffsetY = 30 }
            .Add(new Paragraph("Edition", Courier10)));
        doc.Add(new PageBreak());
        doc.Add(new AnchoredBlock(260) { RelativeTo = AnchorFrame.ContentArea, OffsetY = 300 }
            .Add(new Paragraph("Colophon", Courier10)));

        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        var first = TextAt(pages[0]);
        Assert.Equal(["TITLE", "Name", "Edition"], first.Select(t => t.Text));
        Assert.Equal(20, first[0].X, 5);
        Assert.Equal(400 - (20 + 120) - ascent, first[0].Y, 5);
        Assert.Equal(400 - (20 + 120) - 12 - ascent, first[1].Y, 5);
        Assert.Equal(400 - (380 - 30 - 12) - ascent, first[2].Y, 5);
        var second = TextAt(pages[1]);
        Assert.Equal("Colophon", Assert.Single(second).Text);
        Assert.Equal(400 - (20 + 300) - ascent, second[0].Y, 5);
    }

    /// <summary>
    /// With mirrored margins a content-area block at the left edge follows the outside margin: on a
    /// left-hand page the content area starts at the right margin, so the block does too.
    /// </summary>
    [Fact]
    public void AContentAreaBlockFollowsTheMirroredMarginsOnALeftHandPage()
    {
        using var doc = NewDoc(300, 400);
        doc.Margins = new EdgeInsets(20, 50, 20, 10);
        doc.MirrorMargins = true;
        doc.Add(Block("RECTO", frame: AnchorFrame.ContentArea));
        doc.Add(new PageBreak());
        doc.Add(Block("VERSO", frame: AnchorFrame.ContentArea));

        var pages = PageContents(Save(doc));

        Assert.Equal(10, TextAt(pages[0]).Single().X, 5);
        Assert.Equal(50, TextAt(pages[1]).Single().X, 5);
    }

    // ── Which page ───────────────────────────────────────────────────────────

    private static int PageOfBlock(Action<Document> build, out int pageCount)
    {
        using var doc = Page();
        build(doc);
        var pages = PageContents(Save(doc));
        pageCount = pages.Count;
        return pages.FindIndex(p => Shown(p).Contains("ZZ"));
    }

    /// <summary>
    /// The block is on the first page, a middle page and the last page of a document when the flow
    /// stands there where the block is added; 70 more lines follow it, so the page count is the
    /// lines of the document over 30.
    /// </summary>
    [Theory]
    [InlineData(10, 0)]
    [InlineData(45, 1)]
    [InlineData(90, 2)]
    public void TheBlockIsOnThePageTheFlowHasReached(int lines, int page)
    {
        var onPage = PageOfBlock(d => { d.Add(Fill(lines)); d.Add(Block()); d.Add(Fill(70)); }, out var count);

        Assert.Equal(page, onPage);
        Assert.Equal((int)Math.Ceiling((lines + 70) / 30.0), count);
    }

    /// <summary>The block is on the last page when it is the last element and the flow ends there.</summary>
    [Fact]
    public void ABlockAfterTheLastLineIsOnTheLastPage()
    {
        var onPage = PageOfBlock(d => { d.Add(Fill(75)); d.Add(Block()); }, out var count);

        Assert.Equal(3, count);
        Assert.Equal(2, onPage);
    }

    /// <summary>
    /// A block after an element that fills its page exactly, with no gap after it, is on that page:
    /// the cursor stands at the page's bottom, and the next flow element is what moves to the next.
    /// </summary>
    [Fact]
    public void AfterAnElementThatFillsItsPageExactlyTheBlockIsOnThatPageAndTheNextElementOnTheNext()
    {
        using var doc = Page();
        doc.Add(Fill(30));
        doc.Add(Block());
        doc.Add(new Paragraph("AFTER", Courier10));
        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        Assert.Contains("ZZ", Shown(pages[0]));
        Assert.Contains("L30", Shown(pages[0]));
        Assert.Contains("AFTER", Shown(pages[1]));
    }

    /// <summary>
    /// When the gap after the element that fills its page does not fit in what is left, the gap is
    /// spent first and moves the cursor to the next page, so the block is on the page of the element
    /// that follows. Without any element after it, that makes a page that holds only the block.
    /// </summary>
    [Fact]
    public void AGapThatDoesNotFitMovesTheBlockToTheNextPageWithTheElementAfterIt()
    {
        using var doc = Page();
        doc.Add(Fill(30, spaceAfter: 5));
        doc.Add(Block());
        doc.Add(new Paragraph("AFTER", Courier10));
        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("ZZ", Shown(pages[0]));
        Assert.Contains("ZZ", Shown(pages[1]));
        Assert.Contains("AFTER", Shown(pages[1]));

        using var last = Page();
        last.Add(Fill(30, spaceAfter: 5));
        last.Add(Block());
        var lastPages = PageContents(Save(last));
        Assert.Equal(2, lastPages.Count);
        Assert.Equal(["ZZ"], Shown(lastPages[1]));
    }

    /// <summary>
    /// A block as the last element after a page that fills exactly, with no gap, adds no page.
    /// </summary>
    [Fact]
    public void ABlockAfterAnExactlyFullPageWithNoGapAddsNoPage()
    {
        using var doc = Page();
        doc.Add(Fill(30));
        doc.Add(Block());
        Assert.Single(PageContents(Save(doc)));
    }

    /// <summary>
    /// A heading that asks to stay with the next element stays with the one after the block: the
    /// request reaches past it. Both move to the next page, and the block lands there with them.
    /// </summary>
    [Fact]
    public void AKeepWithNextRequestReachesPastTheBlock()
    {
        using var doc = Page();
        doc.Add(Fill(29));
        doc.Add(new Paragraph("HEAD", Courier10) { KeepWithNext = true });
        doc.Add(Block());
        doc.Add(new Paragraph("AFTER", Courier10));
        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        Assert.Equal(["HEAD", "ZZ", "AFTER"], Shown(pages[1]));
        Assert.DoesNotContain("HEAD", Shown(pages[0]));
    }

    /// <summary>
    /// A page that holds only a block is not blank: the page break after it starts a new page, so a
    /// title page followed by a break is one page and the next element is on the second.
    /// </summary>
    [Fact]
    public void ABlockCountsAsPlacedSoAPageBreakAfterItStartsANewPage()
    {
        using var doc = Page();
        doc.Add(Block());
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("AFTER", Courier10));
        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        Assert.Contains("ZZ", Shown(pages[0]));
        Assert.Contains("AFTER", Shown(pages[1]));
    }

    /// <summary>
    /// The page rule holds the same when a page reference makes the document measure its pages
    /// first: the block is on the page the drawing pass puts it on, and a reference to an anchor
    /// inside it prints that page.
    /// </summary>
    [Fact]
    public void AnAnchorInsideABlockNamesTheDestinationAndAReferencePrintsItsPage()
    {
        var (ascent, _) = Metrics();
        using var doc = Page();
        doc.Add(Fill(30));
        doc.Add(new AnchoredBlock(100) { Position = AnchorPosition.BottomLeft, OffsetX = 15, OffsetY = 40 }
            .Add(new Paragraph("ZZ", Courier10) { Anchor = "inside" }));
        doc.Add(new Paragraph([new TextRun("see page ", Courier10), TextRun.PageReference("inside", Courier10)]));
        var pdf = Save(doc);

        var dest = Dests(pdf)["inside"];
        Assert.Equal(0, dest.Page);
        Assert.Equal(40 + 12, dest.Top, 5);

        // The flow paragraph is on the second page and reads "1", the page the block landed on.
        var pages = PageContents(pdf);
        Assert.Equal(["see page ", "1"], Shown(pages[1]));
        Assert.True(ascent > 0);
    }

    // ── Flow positions for a pending gap ─────────────────────────────────────

    /// <summary>
    /// The space a block is reached with is spent once. The next element is where it would be
    /// without the block, whether the gap fit or not.
    /// </summary>
    [Fact]
    public void TheGapBeforeABlockIsNotSpentTwice()
    {
        using var without = Page();
        without.Add(new Paragraph("P1", Courier10) { SpaceAfter = 20 });
        without.Add(new Paragraph("P2", Courier10));
        using var with = Page();
        with.Add(new Paragraph("P1", Courier10) { SpaceAfter = 20 });
        with.Add(Block());
        with.Add(new Paragraph("P2", Courier10));

        var expected = TextAt(PageContents(Save(without))[0]);
        var actual = TextAt(PageContents(Save(with))[0]).Where(t => t.Text != "ZZ").ToList();

        Assert.Equal(expected, actual);
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void AWidthThatIsNotFiniteOrNotAboveZeroIsRefusedAtCreation(double width)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new AnchoredBlock(width));
        Assert.Equal("width", ex.ParamName);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-0.5)]
    public void AnOffsetThatIsNotFiniteOrIsNegativeIsRefusedWhereItIsSet(double offset)
    {
        Assert.Equal("OffsetX", Assert.Throws<ArgumentOutOfRangeException>(() => new AnchoredBlock(10) { OffsetX = offset }).ParamName);
        Assert.Equal("OffsetY", Assert.Throws<ArgumentOutOfRangeException>(() => new AnchoredBlock(10) { OffsetY = offset }).ParamName);
    }

    [Fact]
    public void NegativeZeroIsAcceptedAsAnOffset()
    {
        var block = new AnchoredBlock(10) { OffsetX = -0.0, OffsetY = -0.0 };
        Assert.Equal(0, block.OffsetX);
    }

    [Fact]
    public void AnEnumerationValueThatIsNotNamedIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnchoredBlock(10) { RelativeTo = (AnchorFrame)7 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnchoredBlock(10) { Position = (AnchorPosition)(-1) });
    }

    [Fact]
    public void ANullElementIsRefusedAndSoIsAnElementWithAKeepOrBreakRequest()
    {
        var block = new AnchoredBlock(10);
        Assert.Throws<ArgumentNullException>(() => block.Add((Paragraph)null!));
        Assert.Throws<ArgumentNullException>(() => block.Add((LineSeparator)null!));
        Assert.Throws<ArgumentNullException>(() => block.Add((LayoutImage)null!));
        Assert.Throws<ArgumentNullException>(() => new Document().Add((AnchoredBlock)null!));

        Assert.Contains("KeepWithNext", Assert.Throws<ArgumentException>(() =>
            block.Add(new Paragraph("a", Courier10) { KeepWithNext = true })).Message, StringComparison.Ordinal);
        Assert.Contains("BreakBefore", Assert.Throws<ArgumentException>(() =>
            block.Add(new Paragraph("a", Courier10) { BreakBefore = PageBreakMode.Page })).Message, StringComparison.Ordinal);
        Assert.Contains("MinLinesAfterBreak", Assert.Throws<ArgumentException>(() =>
            block.Add(new Paragraph("a", Courier10) { MinLinesAfterBreak = 2 })).Message, StringComparison.Ordinal);
        var image = LayoutImage.FromBytes(ImageFixtures.Png());
        Assert.Contains("KeepWithNext", Assert.Throws<ArgumentException>(() =>
            block.Add(new LayoutImage(image.Image) { KeepWithNext = true })).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A block outside the page is refused from the save naming the block. One whose horizontal
    /// extent is outside is refused before any layout, so a second save gives the same message
    /// and not "cannot be saved again".
    /// </summary>
    [Fact]
    public void ABlockOutsideThePageHorizontallyIsRefusedBeforeLayoutAndCanBeRetried()
    {
        using var doc = Page();
        doc.Add(new Paragraph("before", Courier10));
        doc.Add(Block(x: 250));

        var first = Message(() => Save(doc));
        var second = Message(() => Save(doc));

        Assert.Contains("anchored block at element 1", first, StringComparison.Ordinal);
        Assert.Contains("x 250 to 350", first, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", first, StringComparison.Ordinal);
        Assert.Equal(first, second);
    }

    /// <summary>
    /// A block whose height decides that it lies outside is refused after the layout started: the
    /// message says the document cannot be saved again, and a second save says so.
    /// </summary>
    [Fact]
    public void ABlockOutsideThePageVerticallyIsRefusedAfterLayoutAndTheDocumentCannotBeSavedAgain()
    {
        using var doc = Page();
        doc.Add(Block(position: AnchorPosition.BottomLeft, y: 395));

        var first = Message(() => Save(doc));
        var second = Message(() => Save(doc));

        Assert.Contains("anchored block at element 0", first, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", first, StringComparison.Ordinal);
        Assert.Contains("bottom edge at 5", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
    }

    /// <summary>
    /// The page's own edge is inside: a block as wide as the page, one at the bottom edge and one
    /// that ends exactly on the right edge are placed; a width one step of 0.00001 wider
    /// than the page is not.
    /// </summary>
    [Fact]
    public void ABoxExactlyAtThePageEdgeIsPlacedAndOneWrittenStepPastItIsNot()
    {
        using var wide = Page();
        wide.Add(Block(width: 300));
        Assert.Single(PageContents(Save(wide)));

        using var corner = Page();
        corner.Add(Block(position: AnchorPosition.BottomRight));
        Assert.Single(PageContents(Save(corner)));

        using var over = Page();
        over.Add(Block(width: 300.00001, position: AnchorPosition.TopRight));
        Assert.Contains("lies outside", Message(() => Save(over)), StringComparison.Ordinal);

        // The box ends at 376 + 24 = 400, the bottom edge, and one step of 0.00001 lower it is
        // outside.
        using var edge = Page();
        edge.Add(new AnchoredBlock(20) { OffsetY = 376 }.Add(new Paragraph("AA\nBB", Courier10)));
        Assert.Single(PageContents(Save(edge)));
        using var past = Page();
        past.Add(new AnchoredBlock(20) { OffsetY = 376.00001 }.Add(new Paragraph("AA\nBB", Courier10)));
        Assert.Contains("lies outside", Message(() => Save(past)), StringComparison.Ordinal);
    }

    /// <summary>
    /// With mirrored margins the content area moves from page to page, so a block at the left edge
    /// that fits the recto page is refused on the left-hand page where it passes the right edge.
    /// </summary>
    [Fact]
    public void AMirroredContentAreaIsCheckedOnThePageTheBlockLandedOn()
    {
        using var doc = NewDoc(300, 400);
        doc.Margins = new EdgeInsets(20, 100, 20, 10);
        doc.MirrorMargins = true;
        // Recto: content area x 10..200 (width 190), so a block 190 wide at the left edge fits. On a
        // left-hand page the area is x 100..290, so the same block at an offset of 15 spans 115 to 305.
        doc.Add(Block("RECTO", width: 190, frame: AnchorFrame.ContentArea));
        doc.Add(new PageBreak());
        doc.Add(Block("VERSO", width: 190, frame: AnchorFrame.ContentArea, x: 15));

        var message = Message(() => Save(doc));

        Assert.Contains("anchored block at element 2", message, StringComparison.Ordinal);
        Assert.Contains("x 115 to 305", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A right-aligned content-area block that would start left of the page on the recto page is not
    /// refused before layout when it lands on a left-hand page, where it fits: with mirrored margins
    /// the check waits for the page.
    /// </summary>
    [Fact]
    public void AMirroredContentAreaBlockThatFitsTheLeftHandPageIsNotRefusedByTheRectoFrame()
    {
        using var doc = NewDoc(300, 400);
        doc.Margins = new EdgeInsets(20, 100, 20, 10);
        doc.MirrorMargins = true;
        doc.Add(new Paragraph("RECTO", Courier10));
        doc.Add(new PageBreak());
        // Recto frame: right edge 200 - 50 = 150, left -40. Left-hand page: right 290 - 50 = 240, left 50.
        doc.Add(Block("VERSO", width: 190, position: AnchorPosition.TopRight, frame: AnchorFrame.ContentArea, x: 50));

        var pages = PageContents(Save(doc));

        Assert.Equal(50, TextAt(pages[1]).Single(t => t.Text.StartsWith("VERSO", StringComparison.Ordinal)).X, 5);
    }

    [Fact]
    public void AnEmptyBlockIsRefusedBeforeLayoutAndCanBeSavedOnceItHoldsAnElement()
    {
        using var doc = Page();
        var block = new AnchoredBlock(100);
        doc.Add(block);

        Assert.Contains("holds no element", Message(() => Save(doc)), StringComparison.Ordinal);

        block.Add(new Paragraph("ZZ", Courier10));
        Assert.Equal(["ZZ"], Shown(Assert.Single(PageContents(Save(doc)))));
    }

    /// <summary>An element that does not fit the page is refused after the layout, naming the block.</summary>
    [Fact]
    public void AnElementTallerThanThePageIsRefused()
    {
        using var doc = Page();
        doc.Add(new AnchoredBlock(100).Add(Fill(40)));

        var message = Message(() => Save(doc));

        Assert.Contains("anchored block at element 0", message, StringComparison.Ordinal);
        Assert.Contains("does not fit in the room the page has left", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// An artifact block that holds a link, an anchor on a paragraph, an anchor on a run, a page
    /// reference or an anchor on an image is refused before any layout, in an untagged document as
    /// well, so the document does not become invalid when tagging is turned on.
    /// </summary>
    [Theory]
    [InlineData("uri")]
    [InlineData("linkanchor")]
    [InlineData("anchor")]
    [InlineData("runanchor")]
    [InlineData("reference")]
    [InlineData("image")]
    public void AnArtifactBlockThatHoldsANavigationTargetIsRefusedBeforeLayoutWhetherOrNotTaggedAndAsRealContentItIsNot(
        string kind)
    {
        AnchoredBlock Make(bool artifact)
        {
            var block = new AnchoredBlock(100) { IsArtifact = artifact };
            var link = new TextStyle { Font = Courier10.Font, FontSize = 10, LinkUri = "https://example.com/" };
            var toAnchor = new TextStyle { Font = Courier10.Font, FontSize = 10, LinkAnchor = "target" };
            switch (kind)
            {
                case "uri": block.Add(new Paragraph("link", link)); break;
                case "linkanchor": block.Add(new Paragraph("link", toAnchor)); break;
                case "anchor": block.Add(new Paragraph("a", Courier10) { Anchor = "mine" }); break;
                case "runanchor":
                    block.Add(new Paragraph([new TextRun("a", Courier10) { Anchor = "mine" }]));
                    break;
                case "reference":
                    block.Add(new Paragraph([TextRun.PageReference("target", Courier10)]));
                    break;
                default:
                    block.Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 20, Anchor = "mine" });
                    break;
            }

            return block;
        }

        foreach (var tagged in new[] { false, true })
        {
            using var doc = Page();
            doc.Tagged = tagged;
            doc.Add(new Paragraph("target", Courier10) { Anchor = "target" });
            doc.Add(Make(artifact: true));
            var message = Message(() => Save(doc));
            Assert.Contains("is an artifact", message, StringComparison.Ordinal);
            Assert.Contains("Nothing has been laid out", message, StringComparison.Ordinal);
        }

        using var real = Page();
        real.Add(new Paragraph("target", Courier10) { Anchor = "target" });
        real.Add(Make(artifact: false));
        Assert.NotEmpty(Save(real));
    }

    /// <summary>
    /// A link in a real-content block goes through the same checks as a link in the flow: one to a
    /// name nothing holds, and any link under PDF/UA-1, are refused before layout.
    /// </summary>
    [Fact]
    public void ALinkInARealContentBlockIsCheckedBeforeLayoutLikeALinkInTheFlow()
    {
        using var unknown = Page();
        unknown.Add(new AnchoredBlock(100).Add(
            new Paragraph("go", new TextStyle { Font = Courier10.Font, FontSize = 10, LinkAnchor = "nowhere" })));
        var message = Message(() => Save(unknown));
        Assert.Contains("AnchoredBlock 0 (item 0)", message, StringComparison.Ordinal);
        Assert.Contains("no element holds an anchor of that name", message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", message, StringComparison.Ordinal);

        using var ua = Page();
        ua.Conformance = PdfConformance.PdfUA1;
        ua.Add(new Paragraph("t", Courier10) { Anchor = "t" });
        ua.Add(new AnchoredBlock(100).Add(
            new Paragraph("go", new TextStyle { Font = Courier10.Font, FontSize = 10, LinkAnchor = "t" })));
        var uaMessage = Message(() => Save(ua));
        Assert.Contains("PDF/UA-1", uaMessage, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", uaMessage, StringComparison.Ordinal);
    }

    /// <summary>A tab stop beyond the block's width is refused before layout.</summary>
    [Fact]
    public void ATabStopBeyondTheBlocksWidthIsRefusedBeforeLayout()
    {
        using var doc = Page();
        doc.Add(new AnchoredBlock(50).Add(
            new Paragraph("a\tb", Courier10) { TabStops = [new TabStop(80)] }));

        Assert.Contains("tab stop", Message(() => Save(doc)), StringComparison.Ordinal);
    }

    // ── Tagging ──────────────────────────────────────────────────────────────

    private static Document TaggedDoc(PdfConformance claim, Action<Document> build)
    {
        var doc = Page();
        doc.Conformance = claim;
        doc.Tagged = true;
        doc.Language = "en-US";
        doc.Info.Title = "t";
        build(doc);
        return doc;
    }

    /// <summary>
    /// Real content, in reading order at the insertion point: a single paragraph is tagged as in the
    /// flow, several elements are one Div, and the content stream shows the block between the paragraphs around it, not at the
    /// top or the bottom of the page where it is drawn. No Placement attribute is written.
    /// </summary>
    [Fact]
    public void ARealContentBlockIsInReadingOrderAtItsInsertionPointAndSeveralElementsAreOneDiv()
    {
        using var one = TaggedDoc(PdfConformance.None, d =>
        {
            d.Add(new Paragraph("P1", Courier10));
            d.Add(Block("ZZ", position: AnchorPosition.BottomRight));
            d.Add(new Paragraph("P2", Courier10));
        });
        var pdfOne = Save(one);
        Assert.Equal("Document(P,P,P)", StructTree(pdfOne));
        Assert.Equal(["P1", "ZZ", "P2"], Shown(Assert.Single(PageContents(pdfOne))));
        Assert.DoesNotContain("/Placement", Encoding.Latin1.GetString(pdfOne), StringComparison.Ordinal);

        using var several = TaggedDoc(PdfConformance.None, d =>
        {
            d.Add(new Paragraph("P1", Courier10));
            d.Add(new AnchoredBlock(100) { Position = AnchorPosition.BottomRight }
                .Add(new Paragraph("ZZ", Courier10))
                .Add(new LineSeparator())
                .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 20, AltText = "logo" })
                .Add(new Paragraph("YY", Courier10)));
            d.Add(new Paragraph("P2", Courier10));
        });
        var pdfSeveral = Save(several);
        Assert.Equal("Document(P,Div(P,Figure,P),P)", StructTree(pdfSeveral));
        Assert.Equal(["P1", "ZZ", "YY", "P2"], Shown(Assert.Single(PageContents(pdfSeveral))));
    }

    /// <summary>
    /// An artifact block writes one generic artifact, with no marked-content id and no structure
    /// element inside it, and nothing in the tree for the block. The text is in the stream.
    /// </summary>
    [Fact]
    public void AnArtifactBlockIsOneArtifactWithNoMarkedContentIdAndNoStructureElement()
    {
        using var doc = TaggedDoc(PdfConformance.None, d =>
        {
            d.Add(new Paragraph("P1", Courier10));
            d.Add(new AnchoredBlock(100) { IsArtifact = true, Position = AnchorPosition.BottomRight }
                .Add(new Paragraph("ZZ", Courier10))
                .Add(new Paragraph("YY", Courier10))
                .Add(new LineSeparator())
                .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 20 }));
            d.Add(new Paragraph("P2", Courier10));
        });
        var pdf = Save(doc);
        var content = Assert.Single(PageContents(pdf));

        Assert.Equal("Document(P,P)", StructTree(pdf));
        var start = content.IndexOf("/Artifact BMC", StringComparison.Ordinal);
        Assert.True(start >= 0, content);
        var end = content.IndexOf("EMC", start, StringComparison.Ordinal);
        var inside = content[start..end];
        Assert.Contains("(ZZ) Tj", inside, StringComparison.Ordinal);
        Assert.Contains("(YY) Tj", inside, StringComparison.Ordinal);
        Assert.Contains(" Do", inside, StringComparison.Ordinal);
        Assert.DoesNotContain("BDC", inside, StringComparison.Ordinal);
        Assert.DoesNotContain("MCID", inside, StringComparison.Ordinal);
        Assert.Equal(["P1", "ZZ", "YY", "P2"], Shown(content));
        Assert.Equal(2, Regex.Matches(content, @"/P <</MCID \d+>> BDC").Count);

        // A nested artifact is the one the separator would write in a tagged flow: none here.
        Assert.Single(Regex.Matches(content, "/Artifact BMC"));
    }

    /// <summary>An artifact block in a document that is not tagged writes no marked content at all.</summary>
    [Fact]
    public void AnArtifactBlockInAnUntaggedDocumentWritesNoMarkedContent()
    {
        using var doc = Page();
        doc.Add(Block(artifact: true));

        var content = Assert.Single(PageContents(Save(doc)));

        Assert.Equal(["ZZ"], Shown(content));
        Assert.DoesNotContain("BMC", content, StringComparison.Ordinal);
        Assert.DoesNotContain("BDC", content, StringComparison.Ordinal);
    }

    // ── What draws over the block, links, anchors ────────────────────────────

    /// <summary>
    /// The block is drawn where it is reached: before the flow content added after it on the same
    /// page, which therefore draws over it, and after what the page already holds.
    /// </summary>
    [Fact]
    public void TheBlockIsDrawnAfterWhatPrecedesItAndBeforeWhatFollows()
    {
        using var doc = Page();
        doc.Add(new Paragraph("P1", Courier10));
        doc.Add(Block("ZZ", x: 5, y: 5));
        doc.Add(new Paragraph("P2", Courier10));

        Assert.Equal(["P1", "ZZ", "P2"], Shown(Assert.Single(PageContents(Save(doc)))));
    }

    /// <summary>
    /// A link in a real-content block is a link annotation over the box, at the page position the
    /// block has, and not over where the block was added in the flow.
    /// </summary>
    [Fact]
    public void ALinkInABlockIsOverTheBoxAtThePagePosition()
    {
        using var doc = Page();
        doc.Add(new Paragraph("flow", Courier10));
        doc.Add(new AnchoredBlock(100) { Position = AnchorPosition.BottomRight, OffsetX = 20, OffsetY = 30 }
            .Add(new Paragraph("link", new TextStyle { Font = Courier10.Font, FontSize = 10, LinkUri = "https://example.com/x" })));
        var rect = Assert.Single(LinkRects(Save(doc)));

        // The box is x 180..280, bottom edge 30 above the page's bottom; the link covers 4 characters
        // of 6 pt from the left edge.
        Assert.Equal(180, rect[0], 3);
        Assert.Equal(204, rect[2], 3);
        Assert.Equal(30, rect[1], 3);
        Assert.Equal(42, rect[3], 3);
    }

    // ── The continuation bound ───────────────────────────────────────────────

    /// <summary>
    /// A block has a real bound in the continuation limit's scan (X1): an unnamed renderer's bound
    /// is the largest long, which would make every list before it its twin. The bound is a small
    /// number, and a list that moves an entry whole before a block still moves it.
    /// </summary>
    [Fact]
    public void ABlockHasARealContinuationBoundSoListsBeforeItAreNotTheirTwins()
    {
        var pdf = new PdfDocument { Timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) };
        var style = new TextStyle { FontRef = new FontReference(VellumPdf.Fonts.Standard14.Helvetica), FontSize = 10 };
        var renderer = new Rendering.DocumentRenderer(pdf, new PdfRectangle(0, 0, 200, 80), new EdgeInsets(10));
        var anchored = new Rendering.AnchoredBlockRenderer(Block());
        Assert.Equal(2, renderer.ContinuationBoundOf(anchored));

        // The list's second entry is 40 points tall and does not fit under the first on the page of
        // 60 after the lead, so the list moves it whole to the next page; its twin does not.
        var big = new TextStyle { FontRef = new FontReference(VellumPdf.Fonts.Standard14.Helvetica), FontSize = 40 };
        var list = new Elements.ListElement(Elements.ListStyle.OrderedDecimal)
            .Add(new Elements.ListItem("a", style))
            .Add(new Elements.ListItem([new TextRun("mover", big)]) { Style = style });
        renderer.Add(new Rendering.ParagraphRenderer(new Paragraph("lead", style) { Margins = EdgeInsets.Zero }));
        renderer.Add(new Rendering.ListRenderer(list));
        renderer.Add(anchored);
        renderer.Add(new Rendering.ParagraphRenderer(new Paragraph("end", style) { Margins = EdgeInsets.Zero }));
        using var ms = new MemoryStream();
        renderer.Render(ms);

        var pages = PageContents(ms.ToArray());
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("mover", Shown(pages[0]));
        Assert.Contains("mover", Shown(pages[1]));
    }
}
