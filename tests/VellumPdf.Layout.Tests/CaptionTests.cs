// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.CaptionSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.PreformattedSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The caption of a table, a list and an image (#295). The page is 300 by 300 with a 20 pt margin
/// unless a test says otherwise, so the content box is 260 by 260. A 10 pt Courier line is 12 pt
/// tall, the caption's gap is 6 pt, and a table row of one cell is 20 pt tall, so a table's first
/// row starts 18 pt below a one-line caption that is placed before it.
/// </summary>
public sealed class CaptionTests
{
    // ── The structure tree ───────────────────────────────────────────────────

    /// <summary>
    /// A caption placed before a table is the table's first child and holds a P; one placed after
    /// is its last child. The rows are as they are without a caption.
    /// </summary>
    [Fact]
    public void ATableHoldsItsCaptionAsItsFirstOrLastChild()
    {
        using var before = Doc();
        before.Add(Table(2, Cap()));
        Assert.Equal("Document(Table(Caption(P),TR(TD(P)),TR(TD(P))))", Tree(Save(before)));

        using var after = Doc();
        after.Add(Table(2, Cap(), CaptionPlacement.After));
        Assert.Equal("Document(Table(TR(TD(P)),TR(TD(P)),Caption(P)))", Tree(Save(after)));
    }

    /// <summary>
    /// A table that splits shows the caption once. Over two pages and over three, the caption is in
    /// the first Table when placed before and in the last when placed after, and the Table of every
    /// other page holds rows only.
    /// </summary>
    [Theory]
    [InlineData(20, 2)]
    [InlineData(30, 3)]
    public void ASplitTableShowsItsCaptionOnce(int rows, int pages)
    {
        using var before = Doc();
        before.Add(Table(rows, Cap()));
        var pdfBefore = Save(before);
        var tablesBefore = Subtrees(pdfBefore, "Table");
        Assert.Equal(pages, PageTexts(pdfBefore).Count);
        Assert.Equal(pages, tablesBefore.Count);
        Assert.StartsWith("Table(Caption(P),TR(", tablesBefore[0], StringComparison.Ordinal);
        Assert.Single(Regex.Matches(string.Concat(tablesBefore), "Caption"));
        Assert.Equal(1, PageTexts(pdfBefore).SelectMany(p => p).Count(t => t == "Table 1. Totals"));

        using var after = Doc();
        after.Add(Table(rows, Cap(), CaptionPlacement.After));
        var pdfAfter = Save(after);
        var tablesAfter = Subtrees(pdfAfter, "Table");
        Assert.Equal(pages, tablesAfter.Count);
        Assert.EndsWith("TR(TD(P)),Caption(P))", tablesAfter[^1], StringComparison.Ordinal);
        Assert.Single(Regex.Matches(string.Concat(tablesAfter), "Caption"));
        var texts = PageTexts(pdfAfter);
        Assert.Equal(1, texts.SelectMany(p => p).Count(t => t == "Table 1. Totals"));
        Assert.Equal("Table 1. Totals", texts[^1][^1]);
    }

    /// <summary>
    /// A list holds its caption as its first child, ahead of the items, and a list that splits
    /// shows it once.
    /// </summary>
    [Fact]
    public void AListHoldsItsCaptionAsItsFirstChild()
    {
        using var doc = Doc();
        doc.Add(List(2, Cap("List 1")));
        Assert.Equal("Document(L(Caption(P),LI(Lbl(P),LBody(P)),LI(Lbl(P),LBody(P))))", Tree(Save(doc)));

        using var split = Doc();
        split.Add(List(40, Cap("List 1")));
        var pdf = Save(split);
        var lists = Subtrees(pdf, "L");
        Assert.True(lists.Count >= 2);
        Assert.StartsWith("L(Caption(P),LI(", lists[0], StringComparison.Ordinal);
        Assert.Single(Regex.Matches(string.Concat(lists), "Caption"));
        Assert.Equal(1, PageTexts(pdf).SelectMany(p => p).Count(t => t == "List 1"));
    }

    /// <summary>An image with a caption is a Div that holds the Figure and then the Caption, and
    /// the Alt text is the Figure's own.</summary>
    [Fact]
    public void AnImageWithACaptionIsADivOfTheFigureAndTheCaption()
    {
        using var doc = Doc();
        doc.Add(Image(10, 10, Cap("Figure 1. A square"), width: 60));
        var pdf = Save(doc);
        Assert.Equal("Document(Div(Figure,Caption(P)))", Tree(pdf));
        Assert.Contains("/Alt ", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
    }

    /// <summary>An untagged document draws the caption and writes no structure.</summary>
    [Fact]
    public void AnUntaggedDocumentDrawsTheCaptionWithoutStructure()
    {
        using var doc = Doc(tagged: false);
        doc.Add(Table(2, Cap()));
        doc.Add(List(1, Cap("List 1")));
        doc.Add(Image(10, 10, Cap("Figure 1"), width: 60));
        var pdf = Save(doc);
        Assert.DoesNotContain("StructTreeRoot", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
        var shown = PageTexts(pdf).SelectMany(p => p).ToList();
        Assert.Equal(["Table 1. Totals", "R01", "R02", "List 1"], shown.Take(4));
        Assert.Contains("Figure 1", shown);
    }

    // ── Geometry ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The caption's top is the area's top, 20, so its baseline is a font size below it, at 300 -
    /// 20 - 10 = 270, and the first row starts 12 + 6 = 18 pt lower than it would.
    /// </summary>
    [Fact]
    public void ABeforeCaptionStandsAtTheTopAndTheRowsStartBelowItAndItsGap()
    {
        using var plain = Doc();
        plain.Add(Table(1, null));
        using var captioned = Doc();
        captioned.Add(Table(1, Cap()));
        using var spaced = Doc();
        spaced.Add(Table(1, new Caption("Table 1. Totals", Courier10) { Spacing = 0 }));

        var rowY = TmPositions(Assert.Single(PageContents(Save(plain))))[0].Split(' ')[1];
        var withCaption = TmPositions(Assert.Single(PageContents(Save(captioned))));
        var withoutGap = TmPositions(Assert.Single(PageContents(Save(spaced))));

        Assert.Equal("270", withCaption[0].Split(' ')[1]);
        Assert.Equal(double.Parse(rowY, System.Globalization.CultureInfo.InvariantCulture) - 18,
            double.Parse(withCaption[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture), 3);
        Assert.Equal(double.Parse(rowY, System.Globalization.CultureInfo.InvariantCulture) - 12,
            double.Parse(withoutGap[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture), 3);
    }

    /// <summary>
    /// A caption placed after the table stands below its last row and gap. Three 20 pt rows end at
    /// 20 + 60 = 80, the gap ends at 86 and the baseline is at 300 - 86 - 10 = 204.
    /// </summary>
    [Fact]
    public void AnAfterCaptionStandsBelowTheLastRowAndTheGap()
    {
        using var doc = Doc();
        doc.Add(Table(3, Cap(), CaptionPlacement.After));
        var tm = TmPositions(Assert.Single(PageContents(Save(doc))));
        Assert.Equal("204", tm[^1].Split(' ')[1]);
        Assert.Equal("20", tm[^1].Split(' ')[0]);
    }

    /// <summary>The caption wraps at the width of the table, 200 pt, 33 Courier characters a
    /// line.</summary>
    [Fact]
    public void ATableCaptionWrapsAtTheTableWidth()
    {
        using var doc = Doc();
        doc.Add(Table(1, new Caption(new string('a', 33) + " " + new string('b', 5), Courier10)));
        var texts = Shown(Assert.Single(PageContents(Save(doc))));
        Assert.Equal([new string('a', 33), new string('b', 5), "R01"], texts);
    }

    /// <summary>Alignment is a paragraph's: a right-aligned two-character caption ends at the
    /// table's right edge.</summary>
    [Fact]
    public void TheCaptionIsAlignedInTheTableWidth()
    {
        using var doc = Doc();
        doc.Add(Table(1, new Caption("AB", Courier10) { Alignment = HorizontalAlignment.Right }));
        var tm = TmPositions(Assert.Single(PageContents(Save(doc))));
        Assert.Equal("208", tm[0].Split(' ')[0]);
    }

    // ── Keeping together ─────────────────────────────────────────────────────

    private static Paragraph Lines(int count) => new(NoteBlockSupport.Lines(count), Courier10);

    /// <summary>
    /// Twenty lines of 12 pt leave 20 pt on a 260 pt page: a row fits, a row under a caption does
    /// not. The caption goes to the next page with the row, and never stands alone at the bottom of
    /// the first.
    /// </summary>
    [Fact]
    public void ABeforeCaptionMovesWithTheFirstRow()
    {
        using var plain = Doc();
        plain.Add(Lines(20));
        plain.Add(Table(1, null));
        Assert.Single(PageTexts(Save(plain)));

        using var doc = Doc();
        doc.Add(Lines(20));
        doc.Add(Table(1, Cap()));
        var pages = PageTexts(Save(doc));
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("Table 1. Totals", pages[0]);
        Assert.Equal(["Table 1. Totals", "R01"], pages[1]);
    }

    /// <summary>
    /// Twelve lines leave 65 pt, which holds three rows and not the caption below them, so the last
    /// row moves to the next page with the caption.
    /// </summary>
    [Fact]
    public void AnAfterCaptionMovesWithTheLastRow()
    {
        using var plain = Doc(height: 249);
        plain.Add(Lines(12));
        plain.Add(Table(3, null));
        Assert.Single(PageTexts(Save(plain)));

        using var doc = Doc(height: 249);
        doc.Add(Lines(12));
        doc.Add(Table(3, Cap(), CaptionPlacement.After));
        var pdf = Save(doc);
        var pages = PageTexts(pdf);
        Assert.Equal(2, pages.Count);
        Assert.Equal(["R01", "R02"], pages[0].Skip(12));
        Assert.Equal(["R03", "Table 1. Totals"], pages[1]);
        Assert.Equal(["Table(TR(TD(P)),TR(TD(P)))", "Table(TR(TD(P)),Caption(P))"], Subtrees(pdf, "Table"));
    }

    /// <summary>A list's caption moves with its first item.</summary>
    [Fact]
    public void AListCaptionMovesWithTheFirstItem()
    {
        using var doc = Doc();
        doc.Add(Lines(20));
        doc.Add(List(1, Cap("List 1")));
        var pages = PageTexts(Save(doc));
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("List 1", pages[0]);
        Assert.Contains("List 1", pages[1]);
    }

    /// <summary>
    /// A 60 pt image and its 18 pt caption need 78 pt. Twelve lines leave 116 here and fit them; 18
    /// lines leave 44 and do not, so they move together, and the image alone, 60 pt, would not fit
    /// 44 either, which is why the case that matters is the next one: 17 lines leave 56, the image
    /// does not fit, 15 lines leave 80 and both do.
    /// </summary>
    [Fact]
    public void AnImageAndItsCaptionMoveToTheNextPageTogether()
    {
        using var fits = Doc();
        fits.Add(Lines(15));
        fits.Add(Image(10, 10, Cap("Figure 1"), width: 60));
        Assert.Single(PageTexts(Save(fits)));

        // 16 lines leave 68: the image fits it alone and the image with its caption does not.
        using var plain = Doc();
        plain.Add(Lines(16));
        plain.Add(Image(10, 10, null, width: 60));
        Assert.Single(PageTexts(Save(plain)));

        using var doc = Doc();
        doc.Add(Lines(16));
        doc.Add(Image(10, 10, Cap("Figure 1"), width: 60));
        var pages = PageTexts(Save(doc));
        Assert.Equal(2, pages.Count);
        Assert.DoesNotContain("Figure 1", pages[0]);
        Assert.Equal(["Figure 1"], pages[1]);
    }

    // ── FitToPage ────────────────────────────────────────────────────────────

    /// <summary>
    /// A 900 pt square image fitted to a 260 pt content height, less 12 + 6 for the caption, is 242
    /// pt, drawn from y 300 - 20 - 242 = 38. The caption starts at 20 + 242 + 6 = 268, so its
    /// baseline is 300 - 268 - 10 = 22, and it ends at the bottom of the content box.
    /// </summary>
    [Fact]
    public void FitToPageLeavesRoomForTheCaptionAndItsGap()
    {
        using var doc = Doc();
        doc.Add(Image(900, 900, Cap("Figure 1"), fit: true));
        var content = Assert.Single(PageContents(Save(doc)));
        Assert.Contains("242 0 0 242 20 38 cm", content, StringComparison.Ordinal);
        Assert.Equal(["20 22"], TmPositions(content));
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    /// <summary>A caption taller than the content box is refused from the save, naming the
    /// caption.</summary>
    [Fact]
    public void ACaptionTallerThanAPageIsRefused()
    {
        var tall = new Caption(string.Join(' ', Enumerable.Repeat("word", 400)), Courier10);

        using var table = Doc();
        table.Add(Table(1, tall));
        Assert.Contains(
            "The table's caption does not fit the content height of an empty page.",
            Assert.Throws<InvalidOperationException>(() => Save(table)).Message, StringComparison.Ordinal);

        using var list = Doc();
        list.Add(List(1, tall));
        Assert.Contains(
            "The list's caption does not fit the content height of an empty page.",
            Assert.Throws<InvalidOperationException>(() => Save(list)).Message, StringComparison.Ordinal);

        using var image = Doc();
        image.Add(Image(10, 10, tall, width: 60));
        Assert.Contains(
            "The image's caption does not fit the content height of an empty page.",
            Assert.Throws<InvalidOperationException>(() => Save(image)).Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A fixed 260 pt image fills the content box and saves; with a caption the two do not fit an
    /// empty page, and the refusal says what the caption takes.
    /// </summary>
    [Fact]
    public void AFixedImageAndItsCaptionThatDoNotFitAnEmptyPageAreRefused()
    {
        using var plain = Doc();
        plain.Add(Image(10, 10, null, width: 260));
        Assert.Single(PageContents(Save(plain)));

        using var doc = Doc();
        doc.Add(Image(10, 10, Cap("Figure 1"), width: 260));
        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("The caption and its gap take 18pt", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The table's rows and its caption that do not fit an empty page together are
    /// refused.</summary>
    [Fact]
    public void ATableRowThatFitsAPageAloneAndNotWithItsCaptionIsRefusedByName()
    {
        // 13 rows fill the 260 pt box; one row alone is 20. A row taller than the box less the
        // caption is built from a padded cell.
        using var doc = Doc();
        var table = new TableElement { DefaultCellStyle = Courier10, Caption = Cap() };
        table.SetColumnWidths(200);
        table.AddRow().AddCell(new Cell("tall") { Padding = new EdgeInsets(120, 6, 120, 6) });
        doc.Add(table);
        Assert.Contains("caption", Assert.Throws<InvalidOperationException>(() => Save(doc)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AListTakesItsCaptionBeforeTheItemsOnly()
    {
        var ex = Assert.Throws<ArgumentException>(() => new ListElement { CaptionPlacement = CaptionPlacement.After });
        Assert.Equal("CaptionPlacement", ex.ParamName);
        Assert.Contains("should", ex.Message, StringComparison.Ordinal);
        Assert.Contains("32000-1", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("shall", ex.Message, StringComparison.Ordinal);
        Assert.Equal(CaptionPlacement.Before, new ListElement { CaptionPlacement = CaptionPlacement.Before }.CaptionPlacement);
    }

    [Fact]
    public void AnImageTakesItsCaptionAfterTheImageOnly()
    {
        var image = ImageFitToPageTests.Image(4, 4);
        Assert.Equal(CaptionPlacement.After, image.CaptionPlacement);
        var ex = Assert.Throws<ArgumentException>(() => new LayoutImage(image.Image) { CaptionPlacement = CaptionPlacement.Before });
        Assert.Equal("CaptionPlacement", ex.ParamName);
    }

    [Fact]
    public void ACaptionWithNoVisibleTextIsRefusedByTheElementThatReceivesIt()
    {
        foreach (var blank in new[] { new Caption(""), new Caption(" \t \n"), new Caption([]), new Caption([new TextRun(" ", Courier10)]) })
        {
            var table = Assert.Throws<ArgumentException>(() => new TableElement { Caption = blank });
            Assert.Equal("Caption", table.ParamName);
            Assert.Equal("Caption", Assert.Throws<ArgumentException>(() => new ListElement { Caption = blank }).ParamName);
            var image = ImageFitToPageTests.Image(4, 4).Image;
            Assert.Equal("Caption", Assert.Throws<ArgumentException>(() => new LayoutImage(image) { Caption = blank }).ParamName);
        }

        // A null caption is none; a reference holds text only the layout knows.
        Assert.Null(new TableElement { Caption = null }.Caption);
        Assert.NotNull(new TableElement { Caption = new Caption([TextRun.PageReference("t", Courier10)]) }.Caption);
    }

    [Fact]
    public void ThePlacementAndTheGapAreRefusedWhenTheyAreNotValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TableElement { CaptionPlacement = (CaptionPlacement)7 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Spacing = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Spacing = double.NaN });
        Assert.Throws<ArgumentOutOfRangeException>(() => new Caption("a") { Spacing = double.PositiveInfinity });
        Assert.Throws<ArgumentNullException>(() => new Caption((string)null!));
        Assert.Throws<ArgumentNullException>(() => new Caption((IEnumerable<TextRun>)null!));
        Assert.Equal(0, new Caption("a") { Spacing = -0.0 }.Spacing);
    }

    // ── Reading the caption before the layout ────────────────────────────────

    /// <summary>
    /// A link in a caption is refused before any layout under PDF/UA-1, as in a paragraph, naming
    /// the caption, and the document saves once the claim is dropped.
    /// </summary>
    [Fact]
    public void ALinkInACaptionIsRefusedBeforeTheLayoutUnderPdfUa1_AndTheRetrySaves()
    {
        using var doc = Doc();
        doc.Conformance = PdfConformance.PdfUA1;
        var link = new TextStyle { Font = Standard14.Courier, FontSize = 10, LinkAnchor = "target" };
        doc.Add(Table(1, new Caption([new TextRun("see ", Courier10), new TextRun("it", link)])));
        doc.Add(new Paragraph("here", Courier10) { Anchor = "target" });

        var ex = Assert.Throws<InvalidOperationException>(() => Save(doc));
        Assert.Contains("Table 0 (caption)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", ex.Message, StringComparison.Ordinal);

        doc.Conformance = PdfConformance.None;
        var pdf = Save(doc);
        Assert.Equal("Document(Table(Caption(P),TR(TD(P))),P)", Tree(pdf));
        Assert.Contains("/Subtype /Link", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
    }

    /// <summary>A page reference in a caption resolves to the page of its target.</summary>
    [Fact]
    public void APageReferenceInACaptionResolves()
    {
        using var doc = Doc();
        doc.Add(Table(1, new Caption([new TextRun("on page ", Courier10), TextRun.PageReference("later", Courier10)])));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("target", Courier10) { Anchor = "later" });
        var pages = PageTexts(Save(doc));
        Assert.Equal(["on page ", "2", "R01"], pages[0].Take(3).Select(t => t));
    }

    /// <summary>
    /// A link to an anchor on a caption run saves, and the destination is the line the run is on:
    /// the caption's first line, at the top of the area, y = 300 - 20.
    /// </summary>
    [Fact]
    public void ALinkToTheAnchorOfACaptionRunSavesAndLandsOnTheCaption()
    {
        using var doc = Doc();
        var link = new TextStyle { Font = Standard14.Courier, FontSize = 10, LinkAnchor = "cap" };
        doc.Add(new Paragraph([new TextRun("go", link)]));
        doc.Add(Table(1, new Caption([new TextRun("Table 1", Courier10) { Anchor = "cap" }])));
        var dests = Dests(Save(doc));

        // The same run, at the same place, in a paragraph: a run anchor lands where it does there.
        using var reference = Doc();
        reference.Add(new Paragraph([new TextRun("go", link)]));
        reference.Add(new Paragraph([new TextRun("Table 1", Courier10) { Anchor = "cap" }]));
        var expected = Dests(Save(reference))["cap"].Top;
        Assert.Equal(0, dests["cap"].Page);
        Assert.Equal(expected, dests["cap"].Top, 3);
    }

    /// <summary>
    /// The anchor of a captioned table names the top of the unit, the caption's top when the
    /// caption is before the rows, and the same point without a caption.
    /// </summary>
    [Fact]
    public void TheAnchorOfACaptionedElementIsTheTopOfTheUnit()
    {
        using var doc = Doc();
        doc.Add(new TableElement { DefaultCellStyle = Courier10, Anchor = "t", Caption = Cap() }.With(1));
        doc.Add(new ListElement { DefaultStyle = Courier10, Anchor = "l", Caption = Cap("List 1") }.With(1));
        var dests = Dests(Save(doc));
        Assert.Equal(280, dests["t"].Top, 3);

        // The list starts below the table, 18 + 20 = 38 pt tall, and its caption is its top.
        Assert.Equal(280 - 38, dests["l"].Top, 3);
    }

    // ── Reached some other way ───────────────────────────────────────────────

    private sealed class Forwarding(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    /// <summary>
    /// A renderer of the caller's that forwards to the public renderer still draws and tags the
    /// caption, once, and so does a list laid out as its twin.
    /// </summary>
    [Fact]
    public void TheCaptionIsDrawnWhenTheRendererIsReachedThroughACallersRenderer()
    {
        using var table = Doc();
        table.Add(new Forwarding(new TableRenderer(Table(20, Cap()))));
        var pdf = Save(table);
        Assert.Equal(1, PageTexts(pdf).SelectMany(p => p).Count(t => t == "Table 1. Totals"));
        Assert.StartsWith("Table(Caption(P),TR(", Subtrees(pdf, "Table")[0], StringComparison.Ordinal);

        using var list = Doc();
        list.Add(new Forwarding(new ListRenderer(List(2, Cap("List 1")))));
        var listPdf = Save(list);
        Assert.Equal("Document(L(Caption(P),LI(Lbl(P),LBody(P)),LI(Lbl(P),LBody(P))))", Tree(listPdf));
        Assert.Equal(1, PageTexts(listPdf).SelectMany(p => p).Count(t => t == "List 1"));

        using var twin = Doc();
        twin.Add(new ListRenderer(List(40, Cap("List 1"))).Unclamped());
        var twinPdf = Save(twin);
        Assert.Equal(1, PageTexts(twinPdf).SelectMany(p => p).Count(t => t == "List 1"));
        Assert.Single(Regex.Matches(string.Concat(Subtrees(twinPdf, "L")), "Caption"));

        using var tableTwin = Doc();
        tableTwin.Add(new TableRenderer(Table(20, Cap())));
        Assert.Equal(1, PageTexts(Save(tableTwin)).SelectMany(p => p).Count(t => t == "Table 1. Totals"));
    }

    /// <summary>
    /// The continuation bound of a captioned element is a number and two more than that of the
    /// element without the caption, so no element of the document makes the lists before it lay out
    /// as their twins (a renderer the bound does not know answers the largest number).
    /// </summary>
    [Fact]
    public void TheBoundOfACaptionedElementIsTwoMoreThanTheBoundWithoutIt()
    {
        var probe = new DocumentRenderer(new PdfDocument(), new PdfRectangle(0, 0, 300, 300), new EdgeInsets(20));
        long Bound(IRenderer r) => probe.ContinuationBoundOf(r);

        Assert.Equal(Bound(new TableRenderer(Table(3, null))) + 2, Bound(new TableRenderer(Table(3, Cap()))));
        Assert.Equal(Bound(new ListRenderer(List(3, null))) + 2, Bound(new ListRenderer(List(3, Cap()))));
        Assert.Equal(
            Bound(new LayoutImageRenderer(Image(4, 4, null))) + 2,
            Bound(new LayoutImageRenderer(Image(4, 4, Cap()))));
        Assert.True(Bound(new TableRenderer(Table(3, Cap()))) < 1000);

        // A list before captioned elements keeps its own layout: nothing is reported as given up.
        using var doc = Doc();
        doc.Add(List(3, null));
        doc.Add(Table(3, Cap()));
        doc.Add(Image(4, 4, Cap(), width: 40));
        Save(doc);
        Assert.Empty(doc.Diagnostics);
    }
}

internal static class CaptionTestExtensions
{
    internal static TableElement With(this TableElement table, int rows)
    {
        table.SetColumnWidths(200);
        for (var i = 1; i <= rows; i++) table.AddRow().AddCell("R" + i);
        return table;
    }

    internal static ListElement With(this ListElement list, int items)
    {
        for (var i = 1; i <= items; i++) list.Add("I" + i);
        return list;
    }
}
