// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.LinkSupport;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.RunAnchorSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A link or a page reference to the anchor of a run, resolved by the passes that measure the
/// document as it is by the one that draws it, and the places a marker run lands (#719).
/// </summary>
public sealed class RunAnchorLinkTests
{
    private const double Wide = 220;

    private static TextStyle Linked(string name) => new() { Font = VellumPdf.Fonts.Standard14.Courier, FontSize = 10, LinkAnchor = name };

    [Fact]
    public void ALinkToARun_resolvesToTheNamedDestinationOnTheRunsPage()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph([new TextRun("go", Linked("r"))]));
        doc.Add(Anchored(40, 30, "r"));

        var pdf = LinkSupport.Save(doc);

        Assert.Contains(Links(pdf), l => l.Dest == "r");
        Assert.Equal(new Dest(2, Top(30 - (2 * LinesPerPage) + 1)), Dests(pdf)["r"]);
    }

    [Fact]
    public void ALinkToAnUnknownName_isStillRefusedBeforeLayout()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph([new TextRun("go", Linked("missing"))]));
        doc.Add(Anchored(5, 2, "r"));

        var message = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;
        Assert.Contains("no element holds an anchor of that name", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReferenceBeforeTheRun_resolvesInTheMeasuringPasses_toThePageTheRunLandsOn()
    {
        // The label of a reference is read from the pagination of the measuring passes; the
        // contents-like reference comes before a run on the ninth page.
        using var doc = NewPage();
        var contents = new Paragraph([new TextRun("Section on page ", C), TextRun.PageReference("sec", C)]);
        doc.Add(contents);
        doc.Add(new PageBreak());
        doc.Add(new Paragraph(Words(0, 8 * LinesPerPage), C));
        doc.Add(Anchored(5, 3, "sec"));

        // Page 1 is the contents, pages 2 to 9 hold 104 lines, the run is on page 10.
        Assert.Contains("10", Shown(LinkSupport.Save(doc)));
    }

    [Fact]
    public void AReferenceWhoseLabelPushesARunToTheNextLine_movesTheDestinationWithIt()
    {
        // The line holds 16 characters. The reference prints "11", so a 14-character word after it
        // and a space is 17 and wraps; the placeholder label before the pages are counted is one
        // character, where it fits. The destination follows the line the settled text is on.
        using var doc = NewPage();
        doc.Add(new Paragraph(
        [
            TextRun.PageReference("t", C),
            new TextRun(" ", C),
            new TextRun("abcdefghijklmn", C) { Anchor = "r" },
        ]));
        for (var i = 0; i < 10; i++)
        {
            doc.Add(new PageBreak());
            doc.Add(new Paragraph("filler", C));
        }

        doc.Add(new Paragraph("target", C) { Anchor = "t" });

        var pdf = LinkSupport.Save(doc);

        Assert.Contains("11", Shown(pdf));
        AssertAt(pdf, "r", "abcdefghijklmn");
        Assert.Equal(new Dest(0, Top(1)), Dests(pdf)["r"]);
    }

    // ── Below the second level of a list ──────────────────────────────────────────────────────

    [Fact]
    public void ARangeBandLinkToARunBelowTheSecondLevel_isRefusedBeforeLayout_andTheDocumentStaysSaveable()
    {
        // The band sites of a page-label range are read with the document's own, so a range band
        // that links to a run no renderer draws is refused before any layout, as the document's
        // band is. With the sites left out, the refusal came after the layout instead.
        using var doc = DeepDocument(setting: false, withCallerRenderer: false, link: false);
        doc.PageLabel = new PageLabelRange(VellumPdf.Document.PdfPageLabelStyle.Decimal)
        {
            Footer = new RunningBand("f {page}", Linked("d")),
        };

        var first = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;
        Assert.Contains("Nothing has been laid out", first, StringComparison.Ordinal);
        Assert.Contains("Footer band of the range", first, StringComparison.Ordinal);
        Assert.DoesNotContain("cannot be saved again", first, StringComparison.Ordinal);

        var second = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;
        Assert.Equal(first, second);
    }

    private static Document DeepDocument(bool setting, bool withCallerRenderer, bool link)
    {
        var doc = NewPage(width: Wide);
        doc.DrawNestedListLevels = setting;
        if (withCallerRenderer) doc.Add(new Hider(new ParagraphRenderer(new Paragraph("x", C))));
        var top = new ListItem("top");
        var middle = new ListItem("middle");
        middle.AddChild(new ListItem([new TextRun("deep", C) { Anchor = "d" }]));
        top.AddChild(middle);
        doc.Add(new ListElement().Add(top));
        if (link) doc.Add(new Paragraph([new TextRun("go", Linked("d"))]));
        return doc;
    }

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Fact]
    public void ALinkToARunBelowTheSecondLevel_isRefusedBeforeLayout_whenTheLevelsAreNotDrawn_andWhenAListIsATwin()
    {
        using var off = DeepDocument(setting: false, withCallerRenderer: false, link: true);
        var offMessage = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(off)).Message;
        Assert.Contains("an item the layout neither lays out nor draws", offMessage, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", offMessage, StringComparison.Ordinal);

        // A renderer of the caller's makes every list its twin, which draws two levels.
        using var twin = DeepDocument(setting: true, withCallerRenderer: true, link: true);
        var twinMessage = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(twin)).Message;
        Assert.Equal(offMessage, twinMessage.Replace("List 1", "List 0").Replace("Paragraph 2", "Paragraph 1"));
        Assert.Contains("Nothing has been laid out", twinMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void ALinkToARunBelowTheSecondLevel_resolves_whenTheLevelsAreDrawn()
    {
        using var doc = DeepDocument(setting: true, withCallerRenderer: false, link: true);

        var pdf = LinkSupport.Save(doc);

        Assert.Contains(Links(pdf), l => l.Dest == "d");
        AssertAt(pdf, "d", "deep");
    }

    [Fact]
    public void ARunBelowTheSecondLevelInAListTheLimitOrTheCallerMakesATwin_isRefusedAfterTheLayout()
    {
        using var doc = DeepDocument(setting: true, withCallerRenderer: true, link: false);

        var message = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;

        Assert.Contains("The anchor \"d\" on List 1 (item 0, child 0, below the second level) (run 0) was never placed", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARunInAnItemTwoListsDraw_isRefusedBeforeLayout_asTheItemsOwnAnchorIs()
    {
        using var doc = NewPage(width: Wide);
        doc.DrawNestedListLevels = true;
        var shared = new ListItem([new TextRun("deep", C) { Anchor = "d" }]);
        ListElement ListOf()
        {
            var top = new ListItem("top");
            var middle = new ListItem("middle");
            middle.AddChild(shared);
            top.AddChild(middle);
            return new ListElement().Add(top);
        }

        doc.Add(ListOf());
        doc.Add(ListOf());

        var message = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;
        Assert.Contains("is held twice", message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", message, StringComparison.Ordinal);
    }

    // ── A run that draws nothing is a marker ──────────────────────────────────────────────────

    private static Document Marked(string kind, int where)
    {
        const int count = 20;
        var doc = NewPage(width: Wide);
        var marker = new TextRun(" ", C) { Anchor = "m" };
        TextRun[] runs = where switch
        {
            0 => [marker, new TextRun(Words(0, count), C)],
            1 => [new TextRun(Words(0, 7), C), marker, new TextRun(Words(7, count), C)],
            _ => [new TextRun(Words(0, count), C), marker],
        };
        switch (kind)
        {
            case "paragraph":
                doc.Add(new Paragraph(runs));
                break;
            case "heading":
                doc.Add(new Heading(runs));
                break;
            case "item":
                doc.Add(new ListElement().Add(new ListItem(runs)));
                break;
            case "cell":
                var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(180);
                table.AddRow().AddCell(new Cell(runs));
                doc.Add(table);
                break;
            default:
                doc.Add(new NoteBlock().Add(new Paragraph(runs)));
                break;
        }

        return doc;
    }

    [Theory]
    [InlineData("paragraph", 0, 0)]
    [InlineData("paragraph", 1, 7)]
    [InlineData("paragraph", 2, 19)]
    [InlineData("heading", 0, 0)]
    [InlineData("heading", 1, 7)]
    [InlineData("heading", 2, 19)]
    [InlineData("item", 0, 0)]
    [InlineData("item", 1, 7)]
    [InlineData("item", 2, 19)]
    [InlineData("cell", 0, 0)]
    [InlineData("cell", 1, 7)]
    [InlineData("cell", 2, 19)]
    [InlineData("note", 0, 0)]
    [InlineData("note", 1, 7)]
    [InlineData("note", 2, 19)]
    public void AMarkerRun_landsOnTheNextWord_orTheLastLine(string kind, int where, int word)
    {
        using var doc = Marked(kind, where);

        AssertAt(LinkSupport.Save(doc), "m", Word(word));
    }

    [Fact]
    public void AMarkerThatIsTheOnlyRunOfACell_isOnTheCellsFirstLine()
    {
        using var doc = NewPage(width: Wide);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(100, 100);
        var row = table.AddRow();
        var cell = new Cell([new TextRun("", C) { Anchor = "m" }]);
        row.AddCell(cell);
        row.AddCell(new Cell("beside"));
        doc.Add(table);

        Assert.Equal(new Dest(0, Height - Margin - cell.Padding.Top), Where(doc, "m"));
    }

    [Fact]
    public void AMarkerWithNoStyleThatYieldsNoWord_isAccepted_andLandsOnTheNextWord()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph([new TextRun(Words(0, 3), C), new TextRun(" ", null!) { Anchor = "m" }, new TextRun(Words(3, 5), C)]));

        AssertAt(LinkSupport.Save(doc), "m", Word(3));
    }

    [Fact]
    public void ARunOfNoBreakSpaces_isAWordOnItsOwnLine_notAMarkerForTheNextOne()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph([new TextRun(Words(0, 1), C), new TextRun("  ", C) { Anchor = "m" }, new TextRun(" " + Words(1, 2), C)]));

        // The no-break spaces draw, on the second line; as a marker the name would be on the third.
        Assert.Equal(new Dest(0, Top(1)), Where(doc, "m"));
    }

    // A marker made of one white-space character reads as the paragraph reads it, in a cell too: the
    // paragraph's wrap makes every white space but the no-break spaces a word separator, and the cell
    // splits words at U+0020 alone, so the marker has to be judged by the paragraph's predicate and
    // not by the cell's own split. The run before the marker fills line 0 but for one space, so the
    // next word wraps to line 1 and a marker that lands on its own line is told apart from one that
    // lands on the next word's.
    [Theory]
    [InlineData("paragraph", " ", 1)]
    [InlineData("cell", " ", 1)]
    [InlineData("paragraph", "\u2002", 1)]
    [InlineData("cell", "\u2002", 1)]
    [InlineData("paragraph", "\u2003", 1)]
    [InlineData("cell", "\u2003", 1)]
    [InlineData("paragraph", "\u2009", 1)]
    [InlineData("cell", "\u2009", 1)]
    [InlineData("paragraph", "\u3000", 1)]
    [InlineData("cell", "\u3000", 1)]
    [InlineData("paragraph", "\u00A0", 0)]
    [InlineData("cell", "\u00A0", 0)]
    [InlineData("paragraph", "\u202F", 0)]
    [InlineData("cell", "\u202F", 0)]
    [InlineData("paragraph", "\u2007", 0)]
    [InlineData("cell", "\u2007", 0)]
    public void AMarkerOfOneWhiteSpaceCharacter_isOnTheSameLineInACellAsInAParagraph(string kind, string marker, int line)
    {
        using var doc = NewPage();
        TextRun[] runs = [new TextRun("aaaaaaaaaaaaaa", C), new TextRun(marker, C) { Anchor = "m" }, new TextRun(" bbbb", C)];
        if (kind == "paragraph")
        {
            doc.Add(new Paragraph(runs));
        }
        else
        {
            var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(100);
            table.AddRow().AddCell(new Cell(runs) { Padding = new EdgeInsets(0) });
            doc.Add(table);
        }

        Assert.Equal(new Dest(0, Top(line)), Where(doc, "m"));
    }

    // A cell that is laid out unbroken keeps its tabs and line breaks in the text it wraps, and draws
    // none of them, so a marker made of one has to skip it to find the next word: the tab is not a
    // word character. Rows joined by a row span are never cut, so a group too tall for a page gives
    // the cell its breaks up.
    [Fact]
    public void AMarkerOfATabInACellLaidOutUnbroken_isOnTheLineOfTheNextWord()
    {
        using var doc = NewPage(width: 160);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(100, 20);
        TextRun[] runs =
        [
            new TextRun("aaaaaaaaaaaaaa", C),
            new TextRun("\t", C) { Anchor = "m" },
            new TextRun(" bbbb" + string.Concat(Enumerable.Repeat(" \n", 20)), C),
        ];
        table.AddRow().AddCell(new Cell(runs) { RowSpan = 2, Padding = new EdgeInsets(0) }).AddCell("x");
        table.AddRow().AddCell("y");
        doc.Add(table);

        Assert.Equal(new Dest(0, Top(1)), Where(doc, "m"));
        Assert.Contains(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.CellWhiteSpaceDropped);
    }

    // ── Tables ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void RunsInManyCellsAndRows_areEachOnTheLineOfTheirWord_acrossPages()
    {
        using var doc = NewPage(width: Wide);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(90, 90);
        for (var r = 0; r < 12; r++)
        {
            var row = table.AddRow();
            row.AddCell(new Cell([new TextRun("a" + r + " ", C), new TextRun("left" + r, C) { Anchor = "l" + r }]));
            row.AddCell(new Cell([new TextRun("b" + r + " ", C), new TextRun("right" + r, C) { Anchor = "r" + r }, new TextRun(" more", C)]));
        }

        doc.Add(table);
        var pdf = LinkSupport.Save(doc);

        for (var r = 0; r < 12; r++)
        {
            AssertAt(pdf, "l" + r, "a" + r);
            AssertAt(pdf, "r" + r, "b" + r);
        }
    }

    [Fact]
    public void ARunInACellThatSpansRows_isOnTheLineOfItsWord()
    {
        using var doc = NewPage(width: Wide);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(90, 90);
        var first = table.AddRow();
        first.AddCell(new Cell([new TextRun("top ", C), new TextRun("spanned", C) { Anchor = "s" }]) { RowSpan = 2 });
        first.AddCell(new Cell("one"));
        table.AddRow().AddCell(new Cell("two"));
        doc.Add(table);

        AssertAt(LinkSupport.Save(doc), "s", "top");
    }

    [Fact]
    public void ARunInACellOfARowCutBetweenItsLines_isOnTheSliceThatDrawsItsLine()
    {
        using var doc = NewPage(width: Wide);
        doc.Add(new Paragraph(Words(10, 15), C));
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150, 30);
        var row = table.AddRow();
        row.AddCell(new Cell(new[]
        {
            new TextRun(Words(0, 9), C),
            new TextRun(Words(9, 10), C) { Anchor = "early" },
            new TextRun(Words(10, 30), C),
            new TextRun(Words(30, 31), C) { Anchor = "late" },
            new TextRun(Words(31, 40), C),
        }));
        row.AddCell(new Cell("beside"));
        doc.Add(table);

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "early", Word(9));
        AssertAt(pdf, "late", Word(30));
        Assert.True(Dests(pdf)["late"].Page > Dests(pdf)["early"].Page);
    }

    // ── A note block of several paragraphs ───────────────────────────────────────────────────

    [Fact]
    public void RunsInTheParagraphsOfANoteBlock_areEachOnTheLineOfTheirWord()
    {
        using var doc = NewPage(width: Wide);
        var block = new NoteBlock();
        for (var p = 0; p < 4; p++)
            block.Add(new Paragraph([new TextRun(Words(p * 10, (p * 10) + 4), C), new TextRun(Words((p * 10) + 4, (p * 10) + 5), C) { Anchor = "n" + p }]));
        doc.Add(block);
        var pdf = LinkSupport.Save(doc);

        for (var p = 0; p < 4; p++)
            AssertAt(pdf, "n" + p, Word((p * 10) + 4));
    }
}
