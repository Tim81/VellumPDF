// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.GeneratedContentsSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// What the table of contents refuses, with the message each refusal carries (#294). A refusal
/// before any layout leaves the document saveable, so each test saves a second time and expects the
/// same refusal, never "cannot be saved again".
/// </summary>
public sealed class TableOfContentsRefusalTests
{
    private static string Refused(Document doc)
    {
        var first = Assert.Throws<InvalidOperationException>(() => Save(doc));

        // Nothing was laid out, so a retry meets the same refusal and not the one a document that
        // already started its layout gives.
        var second = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Equal(first.Message, second.Message);
        Assert.Contains("Nothing has been laid out", first.Message, StringComparison.Ordinal);
        return first.Message;
    }

    private static Document WithHeading(TableOfContents toc, Heading? heading = null)
    {
        var doc = Page();
        doc.Add(toc);
        doc.Add(heading ?? new Heading("Chapter", Helv(16)));
        return doc;
    }

    // ── The claim ────────────────────────────────────────────────────────────

    [Fact]
    public void UnderPdfUA1_aTableIsRefused_withItsOwnMessage()
    {
        using var doc = FontReportSupport.NewDocument(PdfConformance.PdfUA1);
        doc.Add(new Heading("Chapter", Helv(16)));
        doc.Add(new TableOfContents { EntryStyle = Entry });

        var message = Refused(doc);

        Assert.StartsWith("TableOfContents 1 is a generated table of contents, which a PDF/UA-1 claim refuses", message, StringComparison.Ordinal);
        Assert.Contains("ISO 14289-1, 7.18.5", message, StringComparison.Ordinal);
        Assert.Contains("v2.5", message, StringComparison.Ordinal);
        Assert.DoesNotContain("links to the anchor", message, StringComparison.Ordinal);
    }

    // ── What it lists ────────────────────────────────────────────────────────

    [Fact]
    public void ATableThatListsNothing_isRefused_namingTheDepth()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { Depth = 2 });
        doc.Add(new Heading("Too deep", Helv(16)) { Level = 2 });
        doc.Add(new Heading("Opted out", Helv(16)) { InContents = false });
        doc.Add(new Heading("Negative", Helv(16)) { Level = -1 });

        var message = Refused(doc);

        Assert.StartsWith("TableOfContents 0 lists no heading", message, StringComparison.Ordinal);
        Assert.Contains("Level from 0 to 1 (its Depth is 2)", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADocumentWithOnlyATable_isRefused_asEmpty()
    {
        using var doc = Page();
        doc.Add(new TableOfContents());

        Assert.StartsWith("TableOfContents 0 lists no heading", Refused(doc), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("  \t ", null)]
    [InlineData("Visible", "")]
    [InlineData("Visible", " \u00a0 ")]
    public void AListedHeadingWithAnEmptyTitle_isRefused_namingTheHeading(string text, string? bookmark)
    {
        // U+00A0 is white space for the check, which uses char.IsWhiteSpace.
        using var doc = WithHeading(new TableOfContents(), new Heading(text, Helv(16)) { BookmarkTitle = bookmark });

        var message = Refused(doc);

        Assert.Contains("would list Heading 1 with an empty title", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyTitle_isNotRefused_whenTheHeadingOptsOut()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new Heading("", Helv(16)) { InContents = false });
        doc.Add(new Heading("Listed", Helv(16)));

        Assert.NotEmpty(Save(doc));
    }

    // ── The styles ───────────────────────────────────────────────────────────

    [Fact]
    public void AnEntryStyleThatLinks_isRefused_whicheverPropertyHoldsIt()
    {
        var uri = new TextStyle { Font = Entry.Font, FontSize = 11, LinkUri = "https://example.com/" };
        var anchor = new TextStyle { Font = Entry.Font, FontSize = 11, LinkAnchor = "somewhere" };

        var viaEntry = Refused(WithHeading(new TableOfContents { EntryStyle = uri }));
        var viaAnchor = Refused(WithHeading(new TableOfContents { EntryStyle = anchor }));
        var viaLevel = Refused(WithHeading(new TableOfContents { EntryStyle = Entry, LevelStyles = [Entry, uri] }));

        Assert.Contains("The EntryStyle of TableOfContents 0 sets LinkUri", viaEntry, StringComparison.Ordinal);
        Assert.Contains("The EntryStyle of TableOfContents 0 sets LinkAnchor", viaAnchor, StringComparison.Ordinal);
        Assert.Contains("The LevelStyles[1] of TableOfContents 0 sets LinkUri", viaLevel, StringComparison.Ordinal);
    }

    [Fact]
    public void AnIndentThatLeavesNoWidth_isRefused_beforeLayout()
    {
        using var doc = WithHeading(new TableOfContents { Depth = 3, IndentPerLevel = 140 });

        var message = Refused(doc);

        // 2 x 140 = 280 is the whole content width, so the deepest level has none.
        Assert.StartsWith("TableOfContents 0 indents the deepest of its 3 levels by 280pt", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ALeaderTooSmallToDraw_isRefused_withTheTableNamed()
    {
        var tiny = new TextStyle { Font = Entry.Font, FontSize = 1e-6 };
        using var doc = WithHeading(new TableOfContents { EntryStyle = tiny });

        var message = Refused(doc);

        Assert.StartsWith("TableOfContents 0: Run 0 of a paragraph with a leader tab stop has a font size", message, StringComparison.Ordinal);
    }

    // ── Construction ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-1)]
    public void ADepthOutsideOneToSix_isRefusedAtInit(int depth) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableOfContents { Depth = depth });

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-0.5)]
    public void ANonFiniteOrNegativeLength_isRefusedAtInit(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableOfContents { IndentPerLevel = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableOfContents { EntrySpacing = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableOfContents { SpaceAfter = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new IndexElement { EntrySpacing = value });
        Assert.Throws<ArgumentOutOfRangeException>(() => new IndexElement { SpaceAfter = value });
    }

    [Fact]
    public void AnUndefinedLeaderOrBreak_isRefusedAtInit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableOfContents { Leader = (TabLeader)99 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableOfContents { BreakBefore = (PageBreakMode)99 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new IndexElement { BreakBefore = (PageBreakMode)99 });
    }

    [Fact]
    public void ANullLevelStyle_isRefusedAtInit_namingTheIndex()
    {
        var ex = Assert.Throws<ArgumentException>(() => new TableOfContents { LevelStyles = [Entry, null!] });

        Assert.Contains("Item 1 of the level styles is null", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLevelStylesAreCopied()
    {
        var styles = new List<TextStyle> { Entry };
        var toc = new TableOfContents { LevelStyles = styles };

        styles.Add(Helv(20));

        Assert.Single(toc.LevelStyles!);
    }

    [Fact]
    public void ANullTableOrIndex_isRefusedByAdd()
    {
        using var doc = Page();

        Assert.Throws<ArgumentNullException>(() => doc.Add((TableOfContents)null!));
        Assert.Throws<ArgumentNullException>(() => doc.Add((IndexElement)null!));
    }

    // ── A line that does not fit a page ──────────────────────────────────────

    private static Document TallLine(double leading)
    {
        var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = new TextStyle { Font = Entry.Font, FontSize = 10, Leading = leading } });
        doc.Add(new Heading("Chapter", Helv(16)));
        return doc;
    }

    [Fact]
    public void ALineExactlyAsTallAsThePage_isPlaced()
    {
        // The content area is 400 - 2 x 10 = 380 pt tall and a one-line paragraph is its leading.
        using var doc = TallLine(380);

        Assert.NotEmpty(Save(doc));
    }

    [Fact]
    public void ALineTallerThanThePage_isRefusedAfterLayoutStarted_namingTheHeading()
    {
        using var doc = TallLine(380.001);

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith("An element is too tall to fit on a single page", ex.Message, StringComparison.Ordinal);
        Assert.Contains(
            "The table of contents line for the heading \"Chapter\" does not fit on an empty page", ex.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Save(doc));
    }

    // ── Pages that do not settle ─────────────────────────────────────────────

    // The label of the heading's page decides the height of its line: on page 1 the range prints
    // viii, which does not fit the line with the title, and on page 2 it prints ix, which does. A
    // taller line pushes the heading to page 2 and a shorter one lets it back, so the label cycles.
    private static Document Oscillating()
    {
        var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 8);
        doc.Add(new TableOfContents { EntryStyle = Entry, Leader = TabLeader.None });
        doc.Add(new Paragraph("filler", Helv(9)) { Margins = new EdgeInsets(353, 0, 0, 0) });
        doc.Add(new Heading("H", Helv(16)) { BookmarkTitle = new string('x', 49) });
        return doc;
    }

    [Fact]
    public void ALabelThatCyclesBetweenTwoPages_isRefused_namingTheHeadingAndEveryLabel()
    {
        using var doc = Oscillating();

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            $"the page reference to the heading \"{new string('x', 49)}\" on TableOfContents 0 read '1', 'ix', 'x', 'ix'.",
            ex.Message);
    }

    [Fact]
    public void TheSameDocument_settles_whenTheLabelDoesNotChangeTheHeight()
    {
        using var doc = Oscillating();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal);

        Assert.NotEmpty(Save(doc));
    }

    // ── A label that prints nothing ──────────────────────────────────────────

    [Fact]
    public void ALabelThatPrintsNothing_isRefusedAfterTheLayout_namingTheHeadingByItsTitle()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.None) });
        doc.Add(new Heading("Chapter", Helv(16)));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        var again = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith(
            "The page reference to the heading \"Chapter\" on TableOfContents 0 would print an empty label",
            ex.Message,
            StringComparison.Ordinal);
        Assert.DoesNotContain("_vellum-", ex.Message, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", ex.Message, StringComparison.Ordinal);
        Assert.NotEqual(ex.Message, again.Message);
    }

    // A heading with an anchor of its own is named by that anchor, and so is a reference the caller
    // wrote to it: only a destination the library made up is read as the heading's title.
    [Fact]
    public void ALabelThatPrintsNothing_forAHeadingWithItsOwnAnchor_namesTheAnchor()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.None) });
        doc.Add(new Heading("Chapter", Helv(16)) { Anchor = "chap" });

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.StartsWith(
            "The page reference to the anchor 'chap' on TableOfContents 0 would print an empty " +
            "label",
            ex.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ALabelThatPrintsNothing_forAReferenceTheCallerWrote_namesTheAnchorAsWithoutATable()
    {
        using var doc = Page();
        doc.Add(new TableOfContents { EntryStyle = Entry });
        doc.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.None) });
        doc.Add(new Heading("Chapter", Helv(16)) { Anchor = "chap" });
        doc.Add(new Paragraph(
            [new TextRun("see ", Helv(10)), TextRun.PageReference("chap", Helv(10))]));

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        // The table's own line is first in the walk, so it is the one named; take the caller's
        // reference alone to see its text.
        using var alone = Page();
        alone.Add(new PageBreak { PageLabel = new PageLabelRange(PdfPageLabelStyle.None) });
        alone.Add(new Paragraph("target", Helv(10)) { Anchor = "chap" });
        alone.Add(new Paragraph(
            [new TextRun("see ", Helv(10)), TextRun.PageReference("chap", Helv(10))]));
        var plain = Assert.Throws<InvalidOperationException>(() => Save(alone));

        Assert.DoesNotContain("the heading", ex.Message, StringComparison.Ordinal);
        Assert.StartsWith(
            "The page reference to the anchor 'chap' on Paragraph",
            plain.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ALabelThatCyclesForAHeadingWithItsOwnAnchor_namesTheAnchor()
    {
        using var doc = Page();
        doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.LowerRoman, null, 8);
        doc.Add(new TableOfContents { EntryStyle = Entry, Leader = TabLeader.None });
        doc.Add(new Paragraph("filler", Helv(9)) { Margins = new EdgeInsets(353, 0, 0, 0) });
        doc.Add(new Heading("H", Helv(16))
        {
            BookmarkTitle = new string('x', 49),
            Anchor = "myhead",
        });

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));

        Assert.Equal(
            "Pagination did not settle: the labels of this pass are those of a pass two or more " +
            "passes back: " +
            "the page reference to 'myhead' on TableOfContents 0 read '1', 'ix', 'x', 'ix'.",
            ex.Message);
    }
}
