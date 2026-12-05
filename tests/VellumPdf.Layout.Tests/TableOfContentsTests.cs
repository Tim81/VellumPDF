// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The table of contents (#294): which headings it lists, what a line prints and where, the
/// destinations and links it makes, and how it paginates. Expected positions come from the page
/// geometry (a content area 280 pt wide from x = 10) and from the font's metrics, never from the
/// layout code's own arithmetic.
/// </summary>
public sealed class TableOfContentsTests
{
    private const double ContentLeft = 10;
    private const double ContentRight = 290;

    // Three levels: A, A.1, A.1.1, B, B.1, each after a page break so they land on pages 2 to 6.
    private static Document ThreeLevels(TableOfContents toc)
    {
        var doc = Page();
        doc.Add(new Heading("Contents", Helv(18)) { InContents = false });
        doc.Add(toc);
        foreach (var (title, level) in new[] { ("Alpha", 0), ("Alpha one", 1), ("Alpha one one", 2), ("Beta", 0), ("Beta one", 1) })
        {
            doc.Add(new PageBreak());
            doc.Add(new Heading(title, Helv(16)) { Level = level });
            doc.Add(new Paragraph("body of " + title, Helv(9)));
        }

        return doc;
    }

    // The lines of the table: the shown strings at the entry size, in pairs of a title and a label.
    private static List<(string Title, string Label, double TitleX, double LabelX)> Lines(byte[] pdf)
    {
        var shown = ContentStreamReadback.TextPlacements(LinkSupport.Content(pdf))
            .Where(p => Math.Abs(p.FontSize - Entry.FontSize) < 1e-9 && p.Text.Length > 0)
            .ToList();
        var lines = new List<(string, string, double, double)>();
        for (var i = 0; i + 1 < shown.Count; i += 2)
            lines.Add((shown[i].Text.TrimEnd(), shown[i + 1].Text, shown[i].X, shown[i + 1].X));
        return lines;
    }

    [Theory]
    [InlineData(1, new[] { "Alpha", "Beta" })]
    [InlineData(2, new[] { "Alpha", "Alpha one", "Beta", "Beta one" })]
    [InlineData(3, new[] { "Alpha", "Alpha one", "Alpha one one", "Beta", "Beta one" })]
    public void TheDepth_decidesWhichLevelsAreListed(int depth, string[] expected)
    {
        using var doc = ThreeLevels(new TableOfContents { Depth = depth, EntryStyle = Entry });

        var lines = Lines(Save(doc));

        Assert.Equal(expected, lines.Select(l => l.Title));
    }

    [Fact]
    public void ALine_isIndentedByItsLevel_andEveryLabelEndsAtTheRightEdge()
    {
        using var doc = ThreeLevels(new TableOfContents { Depth = 3, EntryStyle = Entry, IndentPerLevel = 14 });

        var lines = Lines(Save(doc));

        var levels = new[] { 0, 1, 2, 0, 1 };
        for (var i = 0; i < lines.Count; i++)
        {
            Assert.Equal(ContentLeft + (levels[i] * 14), lines[i].TitleX, 4);
            Assert.Equal(ContentRight, lines[i].LabelX + Entry.MeasureString(lines[i].Label), 4);
        }
    }

    [Fact]
    public void TheLabels_arePageNumbersOfTheHeadingsPages()
    {
        using var doc = ThreeLevels(new TableOfContents { Depth = 3, EntryStyle = Entry });

        var pdf = Save(doc);

        // The table is on page 1 and each heading follows a page break, so Alpha is on page 2. The
        // pages are read back from the text, which does not come from the label the lines print.
        Assert.Equal(new[] { "2", "3", "4", "5", "6" }, Lines(pdf).Select(l => l.Label));
        var pages = PageTexts(pdf);
        Assert.Equal(6, pages.Length);
        Assert.Equal(3, PageHolding(pages, "body of Alpha one one"));
    }

    [Fact]
    public void TheLabels_followThePageLabelRanges()
    {
        using var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman);
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) });
        doc.Add(new Heading("First", Helv(16)));
        doc.Add(new PageBreak());
        doc.Add(new Heading("Second", Helv(16)));

        var lines = Lines(Save(doc));

        Assert.Equal(new[] { "1", "2" }, lines.Select(l => l.Label));
    }

    [Fact]
    public void AHeadingThatOptsOut_isNotListed_andANegativeLevelNeverIs()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("Kept", Helv(16)));
        doc.Add(new Heading("Opted out", Helv(16)) { InContents = false });
        doc.Add(new Heading("Negative", Helv(16)) { Level = -1 });
        doc.Add(new Heading("Too deep", Helv(16)) { Level = 3 });
        doc.Add(new Heading("Deepest listed", Helv(16)) { Level = 2 });

        var lines = Lines(Save(doc));

        Assert.Equal(new[] { "Kept", "Deepest listed" }, lines.Select(l => l.Title));
    }

    [Fact]
    public void TheTitle_isTheBookmarkTitleWithControlSpacesRead_asSpaces()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("Visible text", Helv(16)) { BookmarkTitle = "Short\ttitle" });

        var lines = Lines(Save(doc));

        Assert.Equal("Short title", Assert.Single(lines).Title);
    }

    [Fact]
    public void AHeadingWithoutAnAnchor_isGivenAGeneratedDestination_andOneWithAnAnchorKeepsItsName()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("Plain", Helv(16)));
        doc.Add(new Heading("Named", Helv(16)) { Anchor = "named" });

        var pdf = Save(doc);
        var dests = Dests(pdf);

        // The table is renderer 0, so the generated name carries the heading's position, 1.
        Assert.Equal(new[] { "_vellum-toc-1", "named" }, dests.Keys.Order(StringComparer.Ordinal));
        var links = PageLinks(pdf).Select(l => l.Dest).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(new[] { "_vellum-toc-1", "named" }, links);
    }

    [Fact]
    public void TheSameHeadingAddedTwice_hasOneGeneratedNamePerPlacement_andTwoLines()
    {
        using var doc = Page();
        var heading = new Heading("Twice", Helv(16));
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(heading);
        doc.Add(new PageBreak());
        doc.Add(heading);

        var pdf = Save(doc);

        Assert.Equal(new[] { "_vellum-toc-1", "_vellum-toc-3" }, Dests(pdf).Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "1", "2" }, Lines(pdf).Select(l => l.Label));
    }

    [Fact]
    public void EveryLineLinksTwice_theTitleAndTheLabel_toItsHeadingsDestination()
    {
        using var doc = ThreeLevels(new TableOfContents { Depth = 1, EntryStyle = Entry });

        var pdf = Save(doc);
        var dests = Dests(pdf);
        var links = PageLinks(pdf);

        // Two lines, two links each, all on page 1, and each names a destination on the page of the
        // heading it was made for: Alpha is on page 2 (index 1) and Beta on page 5 (index 4).
        Assert.Equal(4, links.Count);
        Assert.All(links, l => Assert.Equal(0, l.Page));
        Assert.Equal(new[] { 1, 1, 4, 4 }, links.Select(l => dests[l.Dest]));
        Assert.True(links[0].X0 < links[1].X0, "the title link is left of the label link");
    }

    [Fact]
    public void ATableThatSpansTwoPages_printsTheRightPageNumbers_andSettles()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        for (var i = 0; i < 50; i++)
        {
            doc.Add(new PageBreak());
            doc.Add(new Heading("Chapter " + i, Helv(16)) { Anchor = "c" + i });
            doc.Add(new Paragraph("body " + i, Helv(9)));
        }

        var pdf = Save(doc);
        var lines = Lines(pdf);
        var pages = PageTexts(pdf);

        // 50 lines of about 15 pt do not fit the 380 pt content area, so the table takes pages 1
        // and 2 and Chapter 0 is on page 3.
        Assert.Equal(50, lines.Count);
        Assert.Contains("Chapter 0", pages[0], StringComparison.Ordinal);
        Assert.Contains("Chapter 49", pages[1], StringComparison.Ordinal);
        Assert.Equal(2, PageHolding(pages, "body 0"));
        for (var i = 0; i < 50; i++)
            Assert.Equal((i + 3).ToString(System.Globalization.CultureInfo.InvariantCulture), lines[i].Label);
    }

    [Fact]
    public void ALineThatWraps_keepsItsLabelOnItsLastLine_andStaysOnOnePage()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading(string.Join(' ', Enumerable.Repeat("wordy", 70)), Helv(16)));

        var pdf = Save(doc);
        var pages = PageTexts(pdf);

        Assert.Equal("1", Lines(pdf)[^1].Label);
        Assert.StartsWith("wordy", pages[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ATableAfterItsHeadings_listsThemToo()
    {
        using var doc = Page();
        doc.Add(new Heading("Before", Helv(16)));
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(new Heading("After", Helv(16)));

        var lines = Lines(Save(doc));

        Assert.Equal(new[] { ("Before", "1"), ("After", "2") }, lines.Select(l => (l.Title, l.Label)));
    }

    [Fact]
    public void TwoTables_bothSettle_andEachListsItsOwnDepth()
    {
        using var doc = ThreeLevels(new TableOfContents { Depth = 1, EntryStyle = Entry });
        doc.Add(new PageBreak());
        doc.Add(new TableOfContents { Depth = 3, EntryStyle = Entry, LevelStyles = [Entry] });

        var lines = Lines(Save(doc));

        Assert.Equal(2 + 5, lines.Count);
    }

    [Fact]
    public void ALevelStyle_setsTheLinesOfItsLevel_andTheEntryStyleTheRest()
    {
        var big = Helv(13);
        using var doc = ThreeLevels(new TableOfContents { Depth = 2, EntryStyle = Entry, LevelStyles = [big] });

        var sizes = ContentStreamReadback.TextPlacements(LinkSupport.Content(Save(doc)))
            .Where(p => p.FontSize is 11 or 13).Select(p => p.FontSize).Distinct().Order().ToList();

        Assert.Equal(new[] { 11d, 13d }, sizes);
    }

    [Fact]
    public void TheLeader_isADottedPath_untilItIsNone()
    {
        string Content(TabLeader leader)
        {
            using var doc = ThreeLevels(new TableOfContents { Depth = 1, EntryStyle = Entry, Leader = leader });
            return LinkSupport.Content(Save(doc));
        }

        Assert.Matches(new Regex(@"\[0 \d+(\.\d+)?\] 0 d"), Content(TabLeader.Dots));
        Assert.DoesNotMatch(new Regex(@"\] 0 d"), Content(TabLeader.None));
    }

    [Fact]
    public void ADocumentWithoutATable_carriesNoGeneratedName()
    {
        using var doc = Page();
        doc.Add(new Heading("Plain", Helv(16)));

        var pdf = Save(doc);

        Assert.DoesNotContain("_vellum", System.Text.Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void AHeadingThatSplitsAcrossPages_hasOneGeneratedDestination_onThePageOfItsFirstLine()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Paragraph("f", Helv(9)) { Margins = new EdgeInsets(270, 0, 0, 0) });
        doc.Add(new Heading(string.Join(" ", Enumerable.Repeat("long heading words", 12)), Helv(18)));

        var pdf = Save(doc);
        var dests = Dests(pdf);

        // The heading is the only text drawn at 18 pt. Its lines are on two pages, and the one
        // destination it was given is on the page of its first line, which the last line of the
        // table, the heading's, reads as its label.
        var content = PreformattedSupport.PageContents(pdf);
        var headingPages = Enumerable.Range(0, content.Count)
            .Where(page => ContentStreamReadback.TextPlacements(content[page]).Any(p => Math.Abs(p.FontSize - 18) < 1e-9))
            .ToList();
        Assert.True(headingPages.Count >= 2);
        Assert.Equal(new[] { "_vellum-toc-2" }, dests.Keys);
        Assert.Equal(headingPages[0], dests["_vellum-toc-2"]);
        Assert.Equal((headingPages[0] + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Lines(pdf)[^1].Label);
    }
}
