// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.FitExactSupport;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>#847: <c>Document.FitExactHeights</c>.</summary>
public sealed class FitExactTests
{
    // The size of the rounding the switch covers, and an excess it does not cover.
    private const double Rounding = 5e-10;
    private const double TooTall = 1e-7;

    public static TheoryData<string> Kinds =>
    [
        "paragraph", "heading", "preformatted", "preformatted line", "list", "list disc", "note", "anchored",
        "pie", "separator", "image",
    ];

    private static string Run(string kind, double excess, bool fit)
    {
        using var doc = NewDocument();
        doc.FitExactHeights = fit;
        // A pie is no wider than its content box, so it needs a page wider than it is tall.
        if (kind == "pie") doc.PageSize = new PdfRectangle(0, 0, 900, PageHeight);
        // An anchored block's room is the page, every other kind's the content area.
        var room = kind == "anchored" ? PageHeight : ContentHeight(72);
        Add(doc, kind, room + excess);
        return Outcome(doc);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void WithTheSwitch_aHeightOverByRoundingIsOnOnePage(string kind)
    {
        Assert.Equal("1", Run(kind, Rounding, fit: true));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void WithoutTheSwitch_aHeightOverByRoundingIsNot(string kind)
    {
        Assert.NotEqual("1", Run(kind, Rounding, fit: false));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void WithTheSwitch_aHeightThatIsTooTallIsStillSplitOrRefused(string kind)
    {
        Assert.NotEqual("1", Run(kind, TooTall, fit: true));
    }

    [Theory]
    [InlineData("paragraph", 472.71, 7)]
    [InlineData("heading", 120.99, 7)]
    [InlineData("preformatted", 472.71, 7)]
    [InlineData("preformatted", 120.99, 7)]
    [InlineData("list", 120.99, 7)]
    // #613 item 41: the third item's room is the height less two items, subtracted one by one.
    [InlineData("list", 60.5, 3)]
    public void TheReportedGeometries_takeOnePageOnlyWithTheSwitch(string kind, double top, int lines)
    {
        foreach (var fit in new[] { false, true })
        {
            using var doc = NewDocument(top);
            doc.FitExactHeights = fit;
            Add(doc, kind, ContentHeight(top), lines);

            Assert.Equal(fit ? "1" : "2", Outcome(doc));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithTheSwitch_aRunningBandLeavesTheSameResult(bool band)
    {
        using var doc = NewDocument(120.99);
        doc.FitExactHeights = true;
        var height = ContentHeight(120.99);
        if (band)
        {
            doc.Footer = new RunningBand("f") { Height = 16 };
            height -= 16;
        }
        Add(doc, "paragraph", height, 7);

        Assert.Equal("1", Outcome(doc));
    }

    // Leading H/n, so n lines are the content height up to the rounding of the division.
    [Fact]
    public void WithTheSwitch_nLinesOfLeadingHOverNAreOnOnePage()
    {
        var split = 0;
        foreach (var top in new[] { 36, 60.5, 72, 120.99, 472.71 })
        {
            for (var n = 2; n <= 60; n++)
            {
                using var on = NewDocument(top);
                on.FitExactHeights = true;
                Add(on, "paragraph", ContentHeight(top), n);
                Assert.Equal("1", Outcome(on));

                using var off = NewDocument(top);
                Add(off, "paragraph", ContentHeight(top), n);
                if (Outcome(off) != "1") split++;
            }
        }

        // The grid holds cases the switch changes.
        Assert.True(split > 0);
    }

    public static TheoryData<string, int> AfterTheGap => new()
    {
        { "anchored block", 1 },
        { "hairline", 1 },
        { "nothing", 1 },
        { "paragraph", 2 },
    };

    // Three lines and the gap after them are the content height: whatever takes no height follows
    // on the same page. Some of these geometries round the gap over the room left.
    [Theory]
    [MemberData(nameof(AfterTheGap))]
    public void WithTheSwitch_aGapThatFillsThePageKeepsWhatTakesNoHeightOnIt(string next, int pages)
    {
        var moved = 0;
        foreach (var top in new[] { 36, 60.5, 72, 120.99, 472.71 })
        {
            foreach (var share in new[] { 0.1, 0.2, 0.25, 0.3, 0.45 })
            {
                var height = ContentHeight(top);
                foreach (var fit in new[] { true, false })
                {
                    using var doc = NewDocument(top);
                    doc.FitExactHeights = fit;
                    doc.Add(new Paragraph(Lines(3), Style(height * (1 - share) / 3))
                    {
                        Margins = EdgeInsets.Zero,
                        SpaceAfter = height * share,
                    });
                    if (next == "anchored block")
                        doc.Add(new AnchoredBlock(100) { OffsetY = 10 }.Add(new Paragraph("y", Style(12))));
                    else if (next == "hairline")
                        doc.Add(new LineSeparator { LineWidth = 0, Margins = EdgeInsets.Zero });
                    else if (next == "paragraph")
                        doc.Add(new Paragraph("y", Style(12)) { Margins = EdgeInsets.Zero });

                    var count = PageCount(Save(doc));
                    if (fit) Assert.Equal(pages, count);
                    else if (count != pages) moved++;
                }
            }
        }

        // The grid holds cases the switch changes.
        Assert.Equal(next is "anchored block" or "hairline", moved > 0);
    }

    // The last block fills what k blocks left; an excess does not add up over them.
    [Theory]
    [InlineData(1, "1")]
    [InlineData(10, "1")]
    [InlineData(30, "1")]
    public void WithTheSwitch_theBlockThatFillsTheRestStays(int blocks, string expected)
    {
        using var doc = NewDocument();
        doc.FitExactHeights = true;
        var h = ContentHeight(72);
        var small = h / 47;
        for (var i = 0; i < blocks; i++) Add(doc, "paragraph", small, 1);
        Add(doc, "paragraph", h - blocks * small + Rounding, 3);

        Assert.Equal(expected, Outcome(doc));
    }

    [Fact]
    public void WithTheSwitch_aSecondFullBlockStartsItsOwnPage()
    {
        using var doc = NewDocument();
        doc.FitExactHeights = true;
        Add(doc, "paragraph", ContentHeight(72) + Rounding);
        Add(doc, "paragraph", ContentHeight(72) + Rounding);

        Assert.Equal("2", Outcome(doc));
    }

    [Fact]
    public void WithTheSwitch_anEntryOfATableOfContentsFits()
    {
        foreach (var fit in new[] { false, true })
        {
            using var doc = NewDocument();
            doc.FitExactHeights = fit;
            doc.Add(new TableOfContents { EntryStyle = Style(ContentHeight(72) + Rounding), SpaceAfter = 0 });
            doc.Add(new PageBreak());
            doc.Add(new Heading("h", Style(12)));

            Assert.Equal(fit ? "2" : "refused", Outcome(doc));
        }
    }

    // The list's pieces are laid out again when they are drawn, with the value Layout read. With
    // eight items the piece that draws seven of them is the one cut before an item.
    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    public void WithTheSwitch_everyItemThatWasPlacedIsDrawn(int items)
    {
        using var doc = NewDocument(120.99);
        doc.FitExactHeights = true;
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero };
        for (var i = 0; i < items; i++) list.Add("x", Style(ContentHeight(120.99) / 7));
        doc.Add(list);

        var pdf = Save(doc);

        Assert.Equal(items == 7 ? 1 : 2, PageCount(pdf));
        Assert.Equal(items, Shown(pdf));
    }

    // The other cut is inside an item, between its lines.
    [Fact]
    public void WithTheSwitch_aListItemCutBetweenItsLinesKeepsEveryLine()
    {
        using var doc = NewDocument(120.99);
        doc.FitExactHeights = true;
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero };
        list.Add(Lines(9), Style(ContentHeight(120.99) / 7));
        doc.Add(list);

        var pdf = Save(doc);

        Assert.Equal(2, PageCount(pdf));
        Assert.Equal(9, Shown(pdf));
    }

    // The marker is laid out again when it is drawn, in the same room as its text.
    [Theory]
    [InlineData(120.99, 7)]
    [InlineData(60.5, 3)]
    public void WithTheSwitch_theMarkerOfTheItemThatFillsThePageIsDrawn(double top, int items)
    {
        using var doc = NewDocument(top);
        doc.FitExactHeights = true;
        var list = new ListElement(ListStyle.OrderedDecimal) { Margins = EdgeInsets.Zero };
        for (var i = 0; i < items; i++) list.Add("x", Style(ContentHeight(top) / items));
        doc.Add(list);

        var pdf = Save(doc);

        Assert.Equal(1, PageCount(pdf));
        Assert.Contains(
            $"({items.ToString(System.Globalization.CultureInfo.InvariantCulture)}.) Tj",
            Normalise(pdf),
            StringComparison.Ordinal);
    }

    // Either side of the documented 0.000000001 pt. A line separator's height is tested as it is.
    [Theory]
    [InlineData(9e-10, true)]
    [InlineData(1.2e-9, false)]
    public void TheTolerance_isWhatTheDocumentationSays(double excess, bool fits)
    {
        Assert.Equal(fits, Run("separator", excess, fit: true) == "1");
    }

    [Theory]
    [InlineData(false, "refused")]
    [InlineData(true, "1")]
    public void InAnAnchoredBlock_aHairlineFollowsElementsThatFillThePage(bool fit, string expected)
    {
        using var doc = NewDocument();
        doc.FitExactHeights = fit;
        var block = new AnchoredBlock(300) { RelativeTo = AnchorFrame.Page };
        block.Add(new Paragraph(Lines(2), Style((PageHeight + Rounding) / 2)) { Margins = EdgeInsets.Zero });
        block.Add(new LineSeparator { LineWidth = 0, Margins = EdgeInsets.Zero });
        doc.Add(block);

        Assert.Equal(expected, Outcome(doc));
    }

    private sealed class HeightRecorder : IRenderer
    {
        public List<double> Offered { get; } = [];

        public LayoutResult Layout(LayoutContext context)
        {
            Offered.Add(context.Area.Height);
            return LayoutResult.Full(context.Area.WithHeight(0));
        }

        public void Draw(DrawContext context)
        {
        }
    }

    [Fact]
    public void WithTheSwitch_aRendererOfTheCallersIsOfferedNoNegativeHeight()
    {
        using var doc = NewDocument();
        doc.FitExactHeights = true;
        var recorder = new HeightRecorder();
        Add(doc, "paragraph", ContentHeight(72) + Rounding);
        doc.Add(recorder);

        Assert.Equal("1", Outcome(doc));
        Assert.Equal(0.0, Assert.Single(recorder.Offered));
    }

    private sealed class Overrunner : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) =>
            LayoutResult.Full(context.Area.WithHeight(context.Area.Height + 100));

        public void Draw(DrawContext context)
        {
        }
    }

    // 100 pt below the area is far more than rounding, so not even what takes no height stays.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterARendererThatEndsBelowItsArea_aHairlineGoesToTheNextPage(bool fit)
    {
        using var doc = NewDocument();
        doc.FitExactHeights = fit;
        doc.Add(new Overrunner());
        doc.Add(new LineSeparator { LineWidth = 0, Margins = EdgeInsets.Zero });

        Assert.Equal("2", Outcome(doc));
    }

    [Fact]
    public void ARendererKeptOverTwoSaves_followsEachDocument()
    {
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero };
        for (var i = 0; i < 7; i++) list.Add("x", Style(ContentHeight(120.99) / 7));
        var renderers = new IRenderer[]
        {
            new ListRenderer(list),
            new ParagraphRenderer(new Paragraph(Lines(7), Style(ContentHeight(120.99) / 7)) { Margins = EdgeInsets.Zero }),
        };

        foreach (var renderer in renderers)
        {
            // A caller's own list renderer is laid out as its twin, which reads the switch too.
            foreach (var fit in new[] { false, true, false })
            {
                using var doc = NewDocument(120.99);
                doc.FitExactHeights = fit;
                doc.Add(renderer);

                Assert.Equal(fit ? "1" : "2", Outcome(doc));
            }
        }
    }

    private sealed class Wrapper(IRenderer inner, bool passTheContextOn) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(
            passTheContextOn ? context.WithArea(context.Area) : new LayoutContext(context.Area));

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Theory]
    [InlineData(true, "1")]
    [InlineData(false, "2")]
    public void ARendererOfTheCallers_passesTheSwitchOnOnlyByPassingTheContext(bool passTheContextOn, string pages)
    {
        using var doc = NewDocument(120.99);
        doc.FitExactHeights = true;
        var paragraph = new Paragraph(Lines(7), Style(ContentHeight(120.99) / 7)) { Margins = EdgeInsets.Zero };
        doc.Add(new Wrapper(new ParagraphRenderer(paragraph), passTheContextOn));

        Assert.Equal(pages, Outcome(doc));
    }

    [Fact]
    public void TheContexts_carryTheSwitch()
    {
        var area = new LayoutBox(0, 0, 1, 1);

        Assert.False(new LayoutContext(area).FitExactHeights);
        Assert.True(new LayoutContext(area) { FitExactHeights = true }.WithArea(area).FitExactHeights);
    }

    // The three layout switches together: a nested list whose deepest entry is a path that is cut
    // at its solidus, filling the content height.
    [Theory]
    [InlineData(false, "2")]
    [InlineData(true, "1")]
    public void WithTheOtherSwitches_aNestedListThatFillsThePageStaysOnIt(bool fit, string pages)
    {
        using var doc = NewDocument(120.99);
        doc.BreakLongWordsAtPlaces = true;
        doc.DrawNestedListLevels = true;
        doc.FitExactHeights = fit;
        var style = Style(ContentHeight(120.99) / 4);
        var path = new string('a', 60) + "/" + new string('b', 60);
        var list = new ListElement(ListStyle.Unordered) { Margins = EdgeInsets.Zero };
        list.Add(new ListItem("x", style).AddChild(new ListItem("x", style).AddChild(path, style)));
        doc.Add(list);

        var pdf = Save(doc);

        Assert.Equal(pages, PageCount(pdf).ToString(System.Globalization.CultureInfo.InvariantCulture));
        // The cut is at the solidus, so one line shows the first segment and its solidus alone.
        Assert.Contains($"({new string('a', 60)}/) Tj", Normalise(pdf), StringComparison.Ordinal);
    }
}
