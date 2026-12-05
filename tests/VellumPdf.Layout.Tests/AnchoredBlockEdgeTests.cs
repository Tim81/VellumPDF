// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.AnchoredBlockSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The anchored block at the page edges and in the refusals: a block exactly on an edge is never
/// refused by its own arithmetic, an edge that rounds past the page's edge always is, each refusal
/// is raised before or after the layout as the class remarks say, and the rest of the keep and
/// tab-stop paths the first round of tests left open.
/// </summary>
public sealed class AnchoredBlockEdgeTests
{
    private static string Zs(int lines) => string.Join('\n', Enumerable.Repeat("ZZ", lines));

    private static string Num(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    // ── Exactly on an edge ───────────────────────────────────────────────────

    /// <summary>
    /// A block on the bottom page edge (a bottom position, offset 0, the page frame) is placed whatever
    /// the page height: the heights below are not binary fractions, and the box is 1 to 25 lines of
    /// Helvetica at five sizes. Every case is saved and shows every line.
    /// </summary>
    [Theory]
    [InlineData(841.89)]
    [InlineData(792)]
    [InlineData(595.28)]
    [InlineData(400)]
    [InlineData(419.53)]
    public void ABottomPositionOnThePageFrameIsNeverRefusedByItsOwnArithmetic(double height)
    {
        var failures = new List<string>();
        var cases = 0;
        foreach (var position in new[] { AnchorPosition.BottomLeft, AnchorPosition.BottomCenter, AnchorPosition.BottomRight })
            foreach (var size in new[] { 9.0, 10, 11, 12, 14 })
                for (var lines = 1; lines <= 25 && (lines * size * 1.2) < height; lines++)
                {
                    cases++;
                    using var doc = NewDoc(300, height);
                    doc.Add(new AnchoredBlock(100) { Position = position }
                        .Add(new Paragraph(Zs(lines), new TextStyle { Font = Standard14.Helvetica, FontSize = size })));
                    try
                    {
                        var shown = Shown(Assert.Single(PageContents(Save(doc))));
                        if (shown.Count != lines) failures.Add($"{position} {size} x{lines}: {shown.Count} lines");
                    }
                    catch (InvalidOperationException e)
                    {
                        failures.Add($"{position} {size} x{lines}: {e.Message[..Math.Min(120, e.Message.Length)]}");
                    }
                }

        Assert.True(cases >= 300, cases.ToString(CultureInfo.InvariantCulture));
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(8)));
    }

    /// <summary>
    /// A left position whose offset is the page width less the block's width ends on the right edge:
    /// 701 widths from 100 to 170 on a page 841.89 wide are placed, as are the right positions with
    /// the same offset (they start on the left edge).
    /// </summary>
    [Fact]
    public void ABlockThatEndsOnTheRightEdgeOfAnA4WidePageIsNeverRefusedByItsOwnArithmetic()
    {
        const double pageWidth = 841.89;
        var failures = new List<string>();
        for (var k = 0; k <= 700; k++)
        {
            var width = 100 + (k / 10.0);
            foreach (var position in new[] { AnchorPosition.TopLeft, AnchorPosition.TopRight })
            {
                using var doc = NewDoc(pageWidth, 400);
                doc.Add(new AnchoredBlock(width) { Position = position, OffsetX = pageWidth - width }
                    .Add(new Paragraph("ZZ", Courier10)));
                try
                {
                    Assert.Single(PageContents(Save(doc)));
                }
                catch (InvalidOperationException e)
                {
                    failures.Add($"{position} width {Num(width)}: {e.Message[..Math.Min(120, e.Message.Length)]}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(8)));
    }

    /// <summary>
    /// A top position whose offset is the page height less the box's height ends on the bottom
    /// edge, and a bottom position with that offset starts on the top edge: both are placed on a page
    /// 841.89 high for boxes of 1 to 60 lines of 13.2 pt (Helvetica 11), whose heights are not
    /// binary fractions. The height is the one the paragraph lays out to.
    /// </summary>
    [Fact]
    public void ABlockThatTouchesTheTopOrBottomEdgeOfAnA4HighPageIsNeverRefusedByItsOwnArithmetic()
    {
        const double pageHeight = 841.89;
        var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 11 };
        var failures = new List<string>();
        var cases = 0;
        for (var lines = 1; lines <= 60; lines++)
        {
            var paragraph = new Paragraph(Zs(lines), style);
            var measured = new Rendering.ParagraphRenderer(paragraph)
                .Layout(new LayoutContext(new LayoutBox(0, 0, 100, 10000))).OccupiedArea!.Value.Height;
            foreach (var position in new[] { AnchorPosition.TopLeft, AnchorPosition.BottomLeft })
            {
                cases++;
                using var doc = NewDoc(300, pageHeight);
                doc.Add(new AnchoredBlock(100) { Position = position, OffsetY = pageHeight - measured }
                    .Add(new Paragraph(Zs(lines), style)));
                try
                {
                    Assert.Equal(lines, Shown(Assert.Single(PageContents(Save(doc)))).Count);
                }
                catch (InvalidOperationException e)
                {
                    failures.Add($"{position} x{lines}: {e.Message[..Math.Min(160, e.Message.Length)]}");
                }
            }
        }

        Assert.Equal(120, cases);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(8)));
    }

    /// <summary>
    /// A block is outside the page when an edge, rounded to at most five decimals, is past the page's edge
    /// rounded the same way: one step of 0.00001 past each edge is refused, and on the edge and one
    /// step inside it is placed, as are the offsets one bit either side of the edge.
    /// The page is 300 x 400, the block 100 wide and two 12 pt lines tall: left position ending at
    /// 300 (offset 200), right position starting at 0 (offset 200), top position ending at 400
    /// (offset 376) and bottom position starting at 0 (offset 376).
    /// </summary>
    [Theory]
    [InlineData(AnchorPosition.TopLeft, true, 200)]
    [InlineData(AnchorPosition.TopRight, true, 200)]
    [InlineData(AnchorPosition.TopLeft, false, 376)]
    [InlineData(AnchorPosition.BottomLeft, false, 376)]
    public void AnEdgeRoundedPastThePageEdgeIsRefusedAndPlacedOtherwise(
        AnchorPosition position, bool horizontal, double edge)
    {
        AnchoredBlock Make(double offset) => new AnchoredBlock(100)
        {
            Position = position,
            OffsetX = horizontal ? offset : 0,
            OffsetY = horizontal ? 0 : offset,
        }.Add(new Paragraph("AA\nBB", Courier10));

        foreach (var inside in new[]
        {
            edge, edge - 0.00001, Math.BitDecrement(edge), Math.BitIncrement(edge),
        })
        {
            using var on = Page();
            on.Add(Make(inside));
            Assert.Single(PageContents(Save(on)));
        }

        using var past = Page();
        past.Add(Make(edge + 0.00001));
        var message = Message(() => Save(past));
        Assert.Contains("lies outside", message, StringComparison.Ordinal);
        Assert.Contains(horizontal ? "Nothing has been laid out" : "cannot be saved again", message,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The refusal prints the block's own rounded edges, not the page's edge: a block one step of
    /// 0.00001 past the right edge says it spans to 300.00001.
    /// </summary>
    [Fact]
    public void ARefusalPrintsTheRoundedEdgesOfTheBlock()
    {
        using var doc = Page();
        doc.Add(new AnchoredBlock(100) { OffsetX = 200.00001 }.Add(new Paragraph("AA", Courier10)));

        var message = Message(() => Save(doc));

        Assert.Contains("it spans x 200.00001 to 300.00001", message, StringComparison.Ordinal);
        Assert.Contains("lies outside the 300 by 400 point page", message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The refusal prints the rounded edge that is past the page on the other three sides too: a
    /// right position one step of 0.00001 too far in has its left edge at -0.00001, a top position
    /// one step too low has its bottom edge at 400.00001, and a bottom position one step too high
    /// has its top edge at -0.00001.
    /// </summary>
    [Theory]
    [InlineData(AnchorPosition.TopRight, true, "it spans x -0.00001 to 99.99999")]
    [InlineData(AnchorPosition.TopLeft, false, "its top edge is at 376.00001 and its bottom edge at 400.00001")]
    [InlineData(AnchorPosition.BottomLeft, false, "its top edge is at -0.00001 and its bottom edge at 23.99999")]
    public void ARefusalPrintsTheOtherThreeRoundedEdges(AnchorPosition position, bool horizontal, string expected)
    {
        using var doc = Page();
        doc.Add(new AnchoredBlock(100)
        {
            Position = position,
            OffsetX = horizontal ? 200.00001 : 0,
            OffsetY = horizontal ? 0 : 376.00001,
        }.Add(new Paragraph("AA\nBB", Courier10)));

        Assert.Contains(expected, Message(() => Save(doc)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A block whose elements fill the page height exactly is placed: a paragraph of 1 to 20 lines
    /// and then an image exactly as tall as the room under it, on a page 841.89 high, where the
    /// recomputed sum of the paragraph and the room is a step off 841.89 in some cases.
    /// </summary>
    [Fact]
    public void ABlockWhoseElementsFillThePageHeightIsPlaced()
    {
        const double pageHeight = 841.89;
        var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 11 };
        var failures = new List<string>();
        var cases = 0;
        var offTheEdge = 0;
        for (var lines = 1; lines <= 20; lines++)
            foreach (var gap in new[] { 0.0, 6.3, 12.7 })
            {
                var measured = new Rendering.ParagraphRenderer(new Paragraph(Zs(lines), style))
                    .Layout(new LayoutContext(new LayoutBox(0, 0, 100, 10000))).OccupiedArea!.Value.Height;
                var used = measured + gap;
                var room = pageHeight - used;
                if (used + room != pageHeight) offTheEdge++;
                cases++;
                using var doc = NewDoc(300, pageHeight);
                doc.Add(new AnchoredBlock(100)
                    .Add(new Paragraph(Zs(lines), style) { SpaceAfter = gap })
                    .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 20, Height = room }));
                try
                {
                    Assert.Single(PageContents(Save(doc)));
                }
                catch (InvalidOperationException e)
                {
                    failures.Add($"{lines} lines, gap {Num(gap)}: {e.Message[..Math.Min(160, e.Message.Length)]}");
                }
            }

        Assert.Equal(60, cases);
        Assert.True(offTheEdge > 0, "no case has a recomputed sum off the page height");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Take(8)));
    }

    /// <summary>
    /// A content-area block is also refused when the edge opposite the one it is aligned to is past
    /// the page, which only a negative margin can cause: a top position under a top margin of -10
    /// starts above the page, a bottom position under a bottom margin of -10 ends below it, and
    /// with the margin at 0, which puts that edge on the page edge, each is placed. A margin of
    /// -0.00001 (one step of 0.00001) is refused too. The edge is known before the layout, so the
    /// refusal comes before it and a second save gives the same message.
    /// </summary>
    [Theory]
    [InlineData(AnchorPosition.TopLeft, true)]
    [InlineData(AnchorPosition.TopCenter, true)]
    [InlineData(AnchorPosition.TopRight, true)]
    [InlineData(AnchorPosition.BottomLeft, false)]
    [InlineData(AnchorPosition.BottomCenter, false)]
    [InlineData(AnchorPosition.BottomRight, false)]
    public void ANegativeMarginThatPutsTheBoxPastThePageIsRefusedBeforeLayout(
        AnchorPosition position, bool top)
    {
        Document Build(double margin)
        {
            var doc = Page();
            doc.Margins = top ? new EdgeInsets(margin, 0, 0, 0) : new EdgeInsets(0, 0, margin, 0);
            doc.Add(new AnchoredBlock(100) { Position = position, RelativeTo = AnchorFrame.ContentArea }
                .Add(new Paragraph("AA", Courier10)));
            return doc;
        }

        using var inside = Build(0);
        Assert.Single(PageContents(Save(inside)));

        // One step of 0.00001 past the page edge, and well past it.
        foreach (var margin in new[] { -0.00001, -10 })
        {
            using var past = Build(margin);
            var message = Message(() => Save(past));
            Assert.Contains("lies outside", message, StringComparison.Ordinal);
            Assert.Contains("Nothing has been laid out", message, StringComparison.Ordinal);
            Assert.Equal(message, Message(() => Save(past)));
        }
    }

    /// <summary>
    /// With mirrored margins the pre-layout edge checks are skipped, so the edge opposite the one a
    /// block is aligned to is tested after the layout: a top position under a top margin of -10, and
    /// a bottom position under a bottom margin of -10, are refused then and say the document cannot
    /// be saved again; with the margin at 0 each is placed.
    /// </summary>
    [Theory]
    [InlineData(AnchorPosition.TopLeft, true)]
    [InlineData(AnchorPosition.BottomRight, false)]
    public void AMirroredBlockWithANegativeMarginIsRefusedAfterLayout(AnchorPosition position, bool top)
    {
        Document Build(double margin)
        {
            var doc = Page();
            doc.MirrorMargins = true;
            doc.Margins = top ? new EdgeInsets(margin, 0, 0, 0) : new EdgeInsets(0, 0, margin, 0);
            doc.Add(new AnchoredBlock(100) { Position = position, RelativeTo = AnchorFrame.ContentArea }
                .Add(new Paragraph("AA", Courier10)));
            return doc;
        }

        using var inside = Build(0);
        Assert.Single(PageContents(Save(inside)));

        foreach (var margin in new[] { -0.00001, -10 })
        {
            using var past = Build(margin);
            var message = Message(() => Save(past));
            Assert.DoesNotContain("Nothing has been laid out", message, StringComparison.Ordinal);
            Assert.Contains("cannot be saved again", message, StringComparison.Ordinal);
        }
    }

    /// <summary>A value that rounds to -0 is printed as 0.</summary>
    [Fact]
    public void AMessageNeverPrintsMinusZero()
    {
        using var doc = Page();
        doc.Add(new AnchoredBlock(100)
        {
            Position = AnchorPosition.TopRight,
            OffsetX = Math.BitIncrement(200),
            OffsetY = 500,
        }
            .Add(new Paragraph("AA", Courier10)));

        var message = Message(() => Save(doc));

        Assert.DoesNotContain("-0 ", message, StringComparison.Ordinal);
        Assert.DoesNotContain("-0,", message, StringComparison.Ordinal);
        Assert.Contains("x 0 to 100", message, StringComparison.Ordinal);
    }

    // ── What the block does to the page count ────────────────────────────────

    /// <summary>
    /// A block counts as placed on its page, so a page break after it, or a break before the next
    /// element, starts a second page where the document without the block has one.
    /// </summary>
    [Fact]
    public void ABlockCountsAsPlacedSoABreakAfterItStartsASecondPageWhereTheDocumentWithoutHasOne()
    {
        static Document Build(bool block, bool breakBefore)
        {
            var doc = Page();
            if (block) doc.Add(Block("T1"));
            if (!breakBefore) doc.Add(new PageBreak());
            doc.Add(new Paragraph("BODY", Courier10) { BreakBefore = breakBefore ? PageBreakMode.Page : PageBreakMode.None });
            return doc;
        }

        foreach (var breakBefore in new[] { false, true })
        {
            using var with = Build(true, breakBefore);
            using var without = Build(false, breakBefore);
            var withPages = PageContents(Save(with));
            var withoutPages = PageContents(Save(without));

            Assert.Equal(2, withPages.Count);
            Assert.Equal(["T1"], Shown(withPages[0]));
            Assert.Equal(["BODY"], Shown(withPages[1]));
            Assert.Single(withoutPages);
        }
    }

    // ── The room under the elements above ────────────────────────────────────

    /// <summary>
    /// Each element fits the page alone and the two together do not: the refusal names the room the
    /// page has left under the elements above, with the measured sizes (two 240 pt paragraphs on a
    /// 400 pt page), and says the document cannot be saved again.
    /// </summary>
    [Fact]
    public void AnElementThatDoesNotFitUnderTheOnesAboveItIsRefusedNamingTheRoomLeft()
    {
        using var doc = Page();
        doc.Add(new AnchoredBlock(100).Add(Fill(20)).Add(Fill(20)));

        var message = Message(() => Save(doc));

        Assert.Contains("does not fit in the room the page has left under the elements above it", message,
            StringComparison.Ordinal);
        Assert.Contains("element 1 of the block", message, StringComparison.Ordinal);
        Assert.Contains("take 240 pt of the 400 pt page", message, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", message, StringComparison.Ordinal);
        Assert.DoesNotContain("taller than the page", message, StringComparison.Ordinal);
    }

    // ── Before or after the layout ───────────────────────────────────────────

    private static AnchoredBlock Mirrored(Document doc, AnchoredBlock block)
    {
        doc.Margins = new EdgeInsets(20, 100, 20, 10);
        doc.MirrorMargins = true;
        return block;
    }

    /// <summary>
    /// Each refusal is raised where the class remarks put it. The ones before the layout give the same
    /// message twice and say nothing has been laid out; the ones after it say the document cannot be
    /// saved again, and the second save says so too.
    /// </summary>
    [Theory]
    [InlineData("empty", true)]
    [InlineData("artifact-link", true)]
    [InlineData("tab-stop", true)]
    [InlineData("left-edge", true)]
    [InlineData("right-edge", true)]
    [InlineData("top-edge", true)]
    [InlineData("bottom-edge", true)]
    [InlineData("bottom-of-box", false)]
    [InlineData("top-of-box", false)]
    [InlineData("element-room", false)]
    [InlineData("mirrored-left", false)]
    [InlineData("mirrored-right", false)]
    [InlineData("mirrored-top-edge", false)]
    public void EachRefusalIsRaisedBeforeOrAfterTheLayoutAsTheClassRemarksSay(string refusal, bool before)
    {
        using var doc = Page();
        doc.Add(new Paragraph("start", Courier10));
        switch (refusal)
        {
            case "empty":
                doc.Add(new AnchoredBlock(100));
                break;
            case "artifact-link":
                doc.Add(new AnchoredBlock(100) { IsArtifact = true }.Add(new Paragraph(
                    "go", new TextStyle { Font = Courier10.Font, FontSize = 10, LinkUri = "https://example.com/" })));
                break;
            case "tab-stop":
                doc.Add(new AnchoredBlock(50).Add(new Paragraph("a\tb", Courier10) { TabStops = [new TabStop(80)] }));
                break;
            case "left-edge":
                doc.Add(Block(width: 250, position: AnchorPosition.TopRight, x: 100));
                break;
            case "right-edge":
                doc.Add(Block(x: 250));
                break;
            case "top-edge":
                doc.Add(Block(y: 500));
                break;
            case "bottom-edge":
                doc.Add(Block(position: AnchorPosition.BottomLeft, y: 500));
                break;
            case "bottom-of-box":
                doc.Add(Block(y: 395));
                break;
            case "top-of-box":
                doc.Add(Block(position: AnchorPosition.BottomLeft, y: 395));
                break;
            case "element-room":
                doc.Add(new AnchoredBlock(100).Add(Fill(20)).Add(Fill(20)));
                break;
            case "mirrored-left":
                doc.Add(Mirrored(doc, Block(width: 250, position: AnchorPosition.TopRight, frame: AnchorFrame.ContentArea)));
                break;
            case "mirrored-right":
                doc.Add(Mirrored(doc, Block(width: 250, frame: AnchorFrame.ContentArea, x: 100)));
                break;
            default:
                doc.Add(Mirrored(doc, Block(frame: AnchorFrame.ContentArea, y: 500)));
                break;
        }

        var first = Message(() => Save(doc));
        var second = Message(() => Save(doc));

        if (before)
        {
            if (refusal != "tab-stop")
                Assert.Contains("Nothing has been laid out", first, StringComparison.Ordinal);
            Assert.Equal(first, second);
        }
        else
        {
            Assert.DoesNotContain("Nothing has been laid out", first, StringComparison.Ordinal);
            Assert.Contains("cannot be saved again", first, StringComparison.Ordinal);
            Assert.NotEqual(first, second);
        }
    }

    // ── Keep runs across blocks ──────────────────────────────────────────────

    /// <summary>
    /// A keep request reaches past one, two or three consecutive blocks, and past a block in a chain
    /// of requests: the heading, every block and the paragraph after them are together on page 2.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AKeepRequestReachesPastConsecutiveBlocks(int blocks)
    {
        using var doc = Page();
        doc.Add(Fill(29));
        doc.Add(new Paragraph("HEAD", Courier10) { KeepWithNext = true });
        for (var i = 0; i < blocks; i++) doc.Add(Block("ZZ"));
        doc.Add(new Paragraph("AFTER", Courier10));

        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        Assert.Equal(["HEAD", .. Enumerable.Repeat("ZZ", blocks), "AFTER"], Shown(pages[1]));
    }

    /// <summary>Two keep requests with a block after each: all of them move together.</summary>
    [Fact]
    public void AChainOfKeepRequestsWithABlockBetweenThemMovesTogether()
    {
        using var doc = Page();
        doc.Add(Fill(28));
        doc.Add(new Paragraph("H1", Courier10) { KeepWithNext = true });
        doc.Add(Block("B1"));
        doc.Add(new Paragraph("H2", Courier10) { KeepWithNext = true });
        doc.Add(Block("B2"));
        doc.Add(new Paragraph("AFTER", Courier10));

        var pages = PageContents(Save(doc));

        Assert.Equal(2, pages.Count);
        Assert.Equal(["H1", "B1", "H2", "B2", "AFTER"], Shown(pages[1]));
    }

    // ── Tab stops ────────────────────────────────────────────────────────────

    /// <summary>
    /// A tab stop is checked against the width the paragraph is laid out in, which is the block's
    /// width less the paragraph's own margins: 80 fits a block 100 wide and does not fit when the
    /// paragraph has 30 of margin.
    /// </summary>
    [Fact]
    public void ATabStopIsCheckedAgainstTheWidthLessTheParagraphsMargins()
    {
        using var fits = Page();
        fits.Add(new AnchoredBlock(100).Add(new Paragraph("a\tb", Courier10) { TabStops = [new TabStop(80)] }));
        Assert.Single(PageContents(Save(fits)));

        using var narrowed = Page();
        narrowed.Add(new AnchoredBlock(100).Add(new Paragraph("a\tb", Courier10)
        {
            TabStops = [new TabStop(80)],
            Margins = new EdgeInsets(0, 0, 0, 30),
        }));
        var message = Message(() => Save(narrowed));
        Assert.Contains("tab stop", message, StringComparison.Ordinal);
    }

    // ── What is tagged ───────────────────────────────────────────────────────

    /// <summary>
    /// A line separator is an artifact in the flow and in a block, so a block of separators has no
    /// structure element; a paragraph and an image are tagged as in the flow.
    /// </summary>
    [Fact]
    public void ALineSeparatorInABlockIsAnArtifactAsItIsInTheFlow()
    {
        static byte[] Tag(Action<Document> build)
        {
            using var doc = new Document { PageSize = new PdfRectangle(0, 0, 300, 400), Tagged = true, Language = "en-US" };
            build(doc);
            return Save(doc);
        }

        var flow = Tag(d => d.Add(new LineSeparator()));
        var one = Tag(d => d.Add(new AnchoredBlock(100).Add(new LineSeparator())));
        var two = Tag(d => d.Add(new AnchoredBlock(100).Add(new LineSeparator()).Add(new LineSeparator())));
        var text = Tag(d => d.Add(new AnchoredBlock(100).Add(new Paragraph("ZZ", Courier10)).Add(new LineSeparator())));

        Assert.Equal("Document", StructTree(flow));
        Assert.Equal("Document", StructTree(one));
        Assert.Equal("Document", StructTree(two));
        Assert.Equal("Document(Div(P))", StructTree(text));

        LayoutImage Image() => new(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 20, AltText = "logo" };
        var flowImage = Tag(d => d.Add(Image()));
        var blockImage = Tag(d => d.Add(new AnchoredBlock(100).Add(Image())));
        var separatorAndImage = Tag(d => d.Add(
            new AnchoredBlock(100).Add(new LineSeparator()).Add(Image())));
        Assert.Equal("Document(Div(Figure))", StructTree(separatorAndImage));
        Assert.Equal("Document(Figure)", StructTree(flowImage));
        Assert.Equal(StructTree(flowImage), StructTree(blockImage));
        Assert.Contains("/Artifact BMC", Assert.Single(PageContents(one)), StringComparison.Ordinal);
    }

    // ── The rounding of the edges ──────────────────

    private static Document ImagesAt(double pageHeight, string set, double offsetY)
    {
        LayoutImage Img(double height, double gap = 0) =>
            new(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
            {
                Width = 50,
                Height = height,
                SpaceAfter = gap,
            };
        var doc = NewDoc(300, pageHeight);
        var block = new AnchoredBlock(100) { OffsetY = offsetY };
        _ = set switch
        {
            "A" => block.Add(Img(37.3, 6.3)).Add(Img(12.34)),
            _ => block.Add(Img(100.1, 6.3)).Add(Img(33.3, 2.7)).Add(Img(0.7)),
        };
        doc.Add(block);
        return doc;
    }

    /// <summary>
    /// The height of a top-position block is measured once at the top of the page and added to the
    /// top it is placed at. Around the bottom edge that sum and a height measured at the final top
    /// differ by a bit, which lands on either side of a rounding boundary: the first block is
    /// placed and the second is refused, and both would flip if the height were measured where the
    /// block is drawn.
    /// </summary>
    [Fact]
    public void ABlocksHeightIsMeasuredAtTheTopOfThePageNotWhereItIsPlaced()
    {
        using var placed = ImagesAt(400, "C", 256.9000049999995);
        Assert.Single(PageContents(Save(placed)));

        using var refused = ImagesAt(841.89, "A", 785.9500049999995);
        Assert.Contains("lies outside", Message(() => Save(refused)), StringComparison.Ordinal);
    }

    /// <summary>
    /// An edge is rounded through the digits the canvas formats, not from its binary value: for the
    /// first offset the bottom edge is a hair below 400.000005, the tie between 400 and 400.00001,
    /// and its digits still round up, so the block is past a 400 pt page; the second offset is
    /// well below the tie and is placed.
    /// </summary>
    [Fact]
    public void AnEdgeIsRoundedThroughItsDigitsNotItsBinaryValue()
    {
        using var refused = ImagesAt(400, "A", 344.0600049999996);
        Assert.Contains("lies outside", Message(() => Save(refused)), StringComparison.Ordinal);

        using var placed = ImagesAt(400, "A", 344.06000499999);
        Assert.Single(PageContents(Save(placed)));
    }

    /// <summary>
    /// The page edge is rounded as the box edge is: on a page 300.000006 wide a block whose right
    /// edge is the page's own right edge is placed, though the unrounded page width is below the
    /// rounded edge.
    /// </summary>
    [Fact]
    public void ThePageEdgeIsRoundedLikeTheBoxEdge()
    {
        using var doc = NewDoc(300.000006, 400);
        doc.Add(new AnchoredBlock(100) { Position = AnchorPosition.TopRight }
            .Add(new Paragraph("AA", Courier10)));
        Assert.Single(PageContents(Save(doc)));
    }

    // ── A page-fitted image ──────────────────────────────────────────────────

    /// <summary>
    /// A page-fitted image is never enlarged and is scaled down to the page's height less what is
    /// above it in the block. The block lays its elements out in the room under its top (top
    /// position) or above its bottom edge (bottom position), so an image taller than the room left
    /// after the elements above it is refused after the layout has started: a 300 pt image at
    /// offset 100 on a 400 pt page ends on the bottom edge and one step of 0.00001 more does not, a
    /// 288 pt image under a 12 pt paragraph is placed and a 290 pt one is not, and a bottom
    /// position with offset 100 takes 300 pt and refuses 350 pt.
    /// </summary>
    [Fact]
    public void AFitToPageImageInABlockWithATopOffsetIsRefusedAfterLayoutOnlyWhenTallerThanTheRoom()
    {
        AnchoredBlock Sized(double height) => new AnchoredBlock(100) { OffsetY = 100 }
            .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
            {
                Width = 50,
                Height = height,
                FitToPage = true,
            });
        foreach (var height in new[] { 50.0, 200, 300 })
        {
            using var fits = Page();
            fits.Add(Sized(height));
            Assert.Single(PageContents(Save(fits)));
        }

        using var over = Page();
        over.Add(Sized(300.00001));
        Assert.Contains("lies outside", Message(() => Save(over)), StringComparison.Ordinal);

        AnchoredBlock UnderText(double height) => new AnchoredBlock(100) { OffsetY = 100 }
            .Add(new Paragraph("AA", Courier10))
            .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
            {
                Width = 50,
                Height = height,
                FitToPage = true,
            });
        using var underFits = Page();
        underFits.Add(UnderText(288));
        Assert.Single(PageContents(Save(underFits)));
        using var underOver = Page();
        underOver.Add(UnderText(290));
        Assert.Contains(
            "cannot be saved again", Message(() => Save(underOver)), StringComparison.Ordinal);

        AnchoredBlock FromBottom(double height) =>
            new AnchoredBlock(100) { Position = AnchorPosition.BottomLeft, OffsetY = 100 }
            .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
            {
                Width = 50,
                Height = height,
                FitToPage = true,
            });
        using var bottomFits = Page();
        bottomFits.Add(FromBottom(300));
        Assert.Single(PageContents(Save(bottomFits)));
        using var bottomOver = Page();
        bottomOver.Add(FromBottom(350));
        Assert.Contains(
            "cannot be saved again", Message(() => Save(bottomOver)), StringComparison.Ordinal);

        AnchoredBlock Make(double offset) => new AnchoredBlock(100) { OffsetY = offset }
            .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image) { Width = 50, Height = 1000, FitToPage = true });

        using var flush = Page();
        flush.Add(Make(0));
        Assert.Single(PageContents(Save(flush)));

        using var offset = Page();
        offset.Add(Make(100));
        var message = Message(() => Save(offset));
        Assert.Contains("lies outside", message, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", message, StringComparison.Ordinal);

        // Anchored to the content area of a page with a 20 pt top margin, the same image reaches 20 pt
        // past the bottom of the page.
        using var area = Page();
        area.Add(new AnchoredBlock(100) { RelativeTo = AnchorFrame.ContentArea }
            .Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
            {
                Width = 50,
                Height = 1000,
                FitToPage = true,
            }));
        Assert.Contains("cannot be saved again", Message(() => Save(area)), StringComparison.Ordinal);
    }

    /// <summary>
    /// At a middle position the block is centred on the frame's centre, so the room a page-fitted
    /// image has is twice the smaller distance from that centre to a page edge. On a 400 pt page
    /// with margins of 80 and 20, the centre of the content area is 230 pt from the top and 170 pt
    /// from the bottom, so 340 pt is placed and 341 pt is not; with margins of 20 and 80 the room is
    /// the same 340 pt; the page frame's centre has the whole 400 pt; and a 12 pt paragraph above the
    /// image takes its height from that room.
    /// </summary>
    [Theory]
    [InlineData(AnchorFrame.ContentArea, AnchorPosition.MiddleLeft, 80.0, 20.0, 0, 340, 341)]
    [InlineData(AnchorFrame.ContentArea, AnchorPosition.Center, 20.0, 80.0, 0, 340, 341)]
    [InlineData(AnchorFrame.ContentArea, AnchorPosition.MiddleRight, 80.0, 20.0, 12, 328, 329)]
    [InlineData(AnchorFrame.Page, AnchorPosition.Center, 80.0, 20.0, 0, 400, 1000)]
    public void AFitToPageImageAtAMiddlePositionHasTwiceTheSmallerDistanceFromTheCentre(
        AnchorFrame frame, AnchorPosition position, double top, double bottom, int paragraphs,
        double fits, double over)
    {
        AnchoredBlock Make(double height)
        {
            var block = new AnchoredBlock(100) { RelativeTo = frame, Position = position };
            if (paragraphs > 0)
            {
                block.Add(new Paragraph("AA", Courier10));
            }

            return block.Add(new LayoutImage(LayoutImage.FromBytes(ImageFixtures.Png()).Image)
            {
                Width = 50,
                Height = height,
                FitToPage = true,
            });
        }

        using var placed = Page();
        placed.Margins = new EdgeInsets(top, 20, bottom, 20);
        placed.Add(Make(fits));
        Assert.Single(PageContents(Save(placed)));

        using var refused = Page();
        refused.Margins = new EdgeInsets(top, 20, bottom, 20);
        refused.Add(Make(over));
        if (frame == AnchorFrame.Page)
        {
            // Scaled to the page's height, so the image is 400 pt and fits whatever its own height.
            Assert.Single(PageContents(Save(refused)));
        }
        else
        {
            Assert.Contains("lies outside", Message(() => Save(refused)), StringComparison.Ordinal);
        }
    }

    // ── Drawing order and the box ────────────────────────────────────────────

    /// <summary>The running header and footer are drawn after the block, so over it.</summary>
    [Fact]
    public void TheRunningHeaderAndFooterAreDrawnAfterTheBlock()
    {
        using var doc = Page();
        doc.Header = new RunningBand("HDR", Courier10);
        doc.Footer = new RunningBand("FTR", Courier10);
        doc.Add(Block("ZZ"));
        doc.Add(new Paragraph("BODY", Courier10));

        var shown = Shown(Assert.Single(PageContents(Save(doc))));

        Assert.Equal(["ZZ", "BODY"], shown.Where(t => t is "ZZ" or "BODY"));
        Assert.True(shown.IndexOf("ZZ") < shown.IndexOf("HDR"), string.Join(",", shown));
        Assert.True(shown.IndexOf("ZZ") < shown.IndexOf("FTR"), string.Join(",", shown));
    }

    /// <summary>
    /// A paragraph's top margin is part of the box, so it lowers the text of a block at the top of the
    /// page by its size; its bottom margin adds no space, as in the flow, so it moves nothing at
    /// either end.
    /// </summary>
    [Fact]
    public void AParagraphsTopMarginIsInsideTheBoxAndItsBottomMarginAddsNothing()
    {
        static double BaselineY(AnchorPosition position, EdgeInsets margins)
        {
            using var doc = Page();
            doc.Add(new AnchoredBlock(100) { Position = position }
                .Add(new Paragraph("AA", Courier10) { Margins = margins }));
            return TextAt(Assert.Single(PageContents(Save(doc)))).Single().Y;
        }

        var none = new EdgeInsets(0);
        var top = new EdgeInsets(10, 0, 0, 0);
        var bottom = new EdgeInsets(0, 0, 10, 0);

        Assert.Equal(-10, BaselineY(AnchorPosition.TopLeft, top) - BaselineY(AnchorPosition.TopLeft, none), 5);
        Assert.Equal(0, BaselineY(AnchorPosition.TopLeft, bottom) - BaselineY(AnchorPosition.TopLeft, none), 5);
        Assert.Equal(0, BaselineY(AnchorPosition.BottomLeft, bottom) - BaselineY(AnchorPosition.BottomLeft, none), 5);
        Assert.Equal(0, BaselineY(AnchorPosition.BottomLeft, top) - BaselineY(AnchorPosition.BottomLeft, none), 5);
    }
}
