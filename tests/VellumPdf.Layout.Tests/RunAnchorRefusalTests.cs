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
/// What an anchor on a run refuses and what it ignores: where each refusal is thrown, with what
/// type, and whether the document can still be saved afterwards (#719).
/// </summary>
public sealed class RunAnchorRefusalTests
{
    private static TextRun Run(string text, string? anchor = null) => new(text, C) { Anchor = anchor };

    private static string Refusal(Document doc) =>
        Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;

    // ── The name ──────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("café")]
    [InlineData("slash/")]
    public void AnInvalidName_isRefusedByTheInitAccessor_asAnElementsAnchorIs(string name)
    {
        var onRun = Assert.Throws<ArgumentException>(() => new TextRun("a", C) { Anchor = name });
        var onElement = Assert.Throws<ArgumentException>(() => new Paragraph("a", C) { Anchor = name });

        Assert.Equal(onElement.ParamName, onRun.ParamName);
        Assert.Equal(onElement.Message, onRun.Message);
    }

    [Fact]
    public void ANameOf128Characters_isRefused_andOneOf127IsAccepted()
    {
        Assert.Throws<ArgumentException>(() => new TextRun("a", C) { Anchor = new string('a', 128) });
        Assert.Equal(127, new TextRun("a", C) { Anchor = new string('a', 127) }.Anchor!.Length);
        Assert.Null(new TextRun("a", C) { Anchor = null }.Anchor);
    }

    // ── A name held twice ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void ATwoRunsWithOneName_areRefusedBeforeAnyLayout_andTheDocumentIsNotMarkedFailed()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph([Run("a "), Run("b", "x")]));
        doc.Add(new Paragraph([Run("c", "x")]));

        var first = Refusal(doc);
        Assert.Contains("is held twice: Paragraph 0 (run 1) and Paragraph 1 (run 0)", first, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", first, StringComparison.Ordinal);

        // Refused again with the same message, not with "cannot be saved again".
        Assert.Equal(first, Refusal(doc));
    }

    [Fact]
    public void OneRunPlacedTwice_isRefusedAsTwoElementsHoldingOneAnchorAre()
    {
        var shared = Run("shared", "x");
        using var inOne = NewPage();
        inOne.Add(new Paragraph([shared, Run(" "), shared]));
        Assert.Contains("Paragraph 0 (run 0) and Paragraph 0 (run 2)", Refusal(inOne), StringComparison.Ordinal);

        using var inTwo = NewPage();
        inTwo.Add(new Paragraph([shared]));
        inTwo.Add(new Heading([shared]));
        Assert.Contains("Paragraph 0 (run 0) and Heading 1 (run 0)", Refusal(inTwo), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunHeldByAnItemAndATableCell_isRefusedNamingTheSiteOfEach()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new ListElement().Add(new ListItem([Run("item", "x")])));
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow().AddCell(new Cell([Run("cell", "x")]));
        doc.Add(table);

        var message = Refusal(doc);
        Assert.Contains("List 0 (item 0) (run 0)", message, StringComparison.Ordinal);
        Assert.Contains("Table 1 (row 0, cell 0) (run 0)", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMessageThatNamesNoRun_isTheOneItAlwaysWas()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph("a", C) { Anchor = "x" });
        doc.Add(new Paragraph("b", C) { Anchor = "x" });

        Assert.StartsWith("The anchor \"x\" is held by two elements: Paragraph 0 and Paragraph 1. ", Refusal(doc), StringComparison.Ordinal);
    }

    // ── A band ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ARunWithAnAnchorInABandZone_isRefusedByTheConstructor_naming_runs()
    {
        var ex = Assert.Throws<ArgumentException>(() => new BandZone([Run("a"), Run("b", "x")]));

        Assert.Equal("runs", ex.ParamName);
        Assert.Contains("The run at index 1 has an anchor", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARunWithALinkAndAnAnchorInABandZone_getsTheMessageForTheLink()
    {
        var linked = new TextStyle { Font = VellumPdf.Fonts.Standard14.Courier, FontSize = 10, LinkUri = "https://example.com" };
        var withAnchor = Assert.Throws<ArgumentException>(() => new BandZone([new TextRun("a", linked) { Anchor = "x" }]));
        var without = Assert.Throws<ArgumentException>(() => new BandZone([new TextRun("a", linked)]));

        Assert.Equal(without.Message, withAnchor.Message);
        Assert.Contains("sets a link", withAnchor.Message, StringComparison.Ordinal);
    }

    // ── A row that repeats ────────────────────────────────────────────────────────────────────

    private static Document TableOf(params (bool Header, string? Anchor)[] rows)
    {
        var doc = NewPage(width: 220);
        var table = new TableElement().SetColumnWidths(100);
        foreach (var (header, anchor) in rows)
            table.AddRow(header).AddCell(new Cell([Run("cell", anchor)]));
        doc.Add(table);
        return doc;
    }

    [Fact]
    public void ARunInARowThatRepeatsAsAHeader_isRefusedBeforeLayout_whetherOrNotTheTableSplits()
    {
        // One short table that never splits, and one that runs over three pages.
        using var short1 = TableOf((true, "h"), (false, null));
        var message = Refusal(short1);
        Assert.Contains("is on a run of Table 0 (row 0, cell 0) (run 0)", message, StringComparison.Ordinal);
        Assert.Contains("drawn again at the top of every page", message, StringComparison.Ordinal);
        Assert.Contains("Nothing has been laid out", message, StringComparison.Ordinal);
        Assert.Equal(message, Refusal(short1));

        using var tall = NewPage(width: 220);
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow(true).AddCell(new Cell([Run("head", "h")]));
        for (var i = 0; i < 80; i++) table.AddRow().AddCell(new Cell("row " + i));
        tall.Add(table);
        Assert.Contains("drawn again", Refusal(tall), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunInASecondHeaderRowOfTheRepeatedRun_isRefusedToo()
    {
        using var doc = TableOf((true, null), (true, "h2"), (false, null));

        Assert.Contains("Table 0 (row 1, cell 0) (run 0)", Refusal(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunInAHeaderRowThatDoesNotRepeat_isAccepted_andPlacedOnce()
    {
        // A header row after a data row, and a table of nothing but header rows, are drawn once.
        using var late = TableOf((false, null), (true, "late"));
        Assert.Equal(0, Where(late, "late").Page);

        using var only = TableOf((true, "a"), (true, "b"));
        var dests = Dests(LinkSupport.Save(only));
        Assert.Equal(["a", "b"], dests.Keys.Order());
    }

    // ── What is never drawn ───────────────────────────────────────────────────────────────────

    [Fact]
    public void ARunOnALineBeforeTheStartLineOfARendererYouBuilt_isRefusedAfterTheLayout()
    {
        using var doc = NewPage();
        doc.Add(new ParagraphRenderer(Anchored(10, 1, "r"), startLine: 3));

        var message = Refusal(doc);
        Assert.Contains("The anchor \"r\" on Paragraph 0 (run 1) was never placed", message, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", Refusal(doc), StringComparison.Ordinal);

        // The message for a run names the line, as the message for an element names the element.
        Assert.Contains("does not draw the line that run is on", message, StringComparison.Ordinal);
        Assert.DoesNotContain("does not draw that element", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARunInARowBeforeTheStartRowOfARendererYouBuilt_isRefusedAfterTheLayout()
    {
        using var doc = NewPage(width: 220);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        table.AddRow().AddCell(new Cell([Run("first", "before")]));
        table.AddRow().AddCell(new Cell([Run("second", "after")]));
        doc.Add(new Rendering.Table.TableRenderer(table, startRow: 1));

        var message = Refusal(doc);

        Assert.Contains("The anchor \"before\" on Table 0 (row 0, cell 0) (run 0) was never placed", message, StringComparison.Ordinal);
        Assert.Contains("does not draw the line that run is on", message, StringComparison.Ordinal);
        Assert.Contains("before the start row of a table renderer", message, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", Refusal(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunInARowOnTheStartRowOfARendererYouBuilt_isPlacedThere()
    {
        using var doc = NewPage(width: 220);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        table.AddRow().AddCell("first");
        table.AddRow().AddCell(new Cell([Run("second", "after")]) { Padding = new EdgeInsets(0) });
        doc.Add(new Rendering.Table.TableRenderer(table, startRow: 1));

        Assert.Equal(new Dest(0, Top(0)), Where(doc, "after"));
    }

    [Fact]
    public void ARunInAnItemBeforeTheStartItemOfARendererYouBuilt_isRefusedAfterTheLayout()
    {
        using var doc = NewPage(width: 220);
        var list = new ListElement().Add(new ListItem([Run("first", "before")])).Add(new ListItem([Run("second", "after")]));
        doc.Add(new ListRenderer(list, startItem: 1));

        var message = Refusal(doc);

        Assert.Contains("The anchor \"before\" on List 0 (item 0) (run 0) was never placed", message, StringComparison.Ordinal);
        Assert.Contains("before the start item of a list renderer", message, StringComparison.Ordinal);
        Assert.Contains("cannot be saved again", Refusal(doc), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunOnTheStartLineOfARendererYouBuilt_isPlacedThere()
    {
        using var doc = NewPage();
        doc.Add(new ParagraphRenderer(Anchored(10, 3, "r"), startLine: 3));

        Assert.Equal(new Dest(0, Top(0)), Where(doc, "r"));
    }

    [Fact]
    public void ARunInAnItemBelowTheSecondLevel_isRefusedAfterTheLayout_whenTheLevelsAreNotDrawn()
    {
        foreach (var setting in new[] { false, true })
        {
            using var doc = NewPage(width: 220);
            doc.DrawNestedListLevels = setting;
            doc.Add(new Paragraph("filler", C));
            var top = new ListItem("top");
            var middle = new ListItem("middle");
            middle.AddChild(new ListItem([Run("deep", "d")]));
            top.AddChild(middle);
            doc.Add(new ListElement().Add(top));

            if (setting)
            {
                // Drawn with every level: placed at the item.
                Assert.Equal(0, Where(doc, "d").Page);
            }
            else
            {
                var message = Refusal(doc);
                Assert.Contains("The anchor \"d\" on List 1 (item 0, child 0, below the second level) (run 0) was never placed", message, StringComparison.Ordinal);
                Assert.Contains("cannot be saved again", Refusal(doc), StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void ARunInACellThatARowSpanPushesPastTheLastColumn_isRefusedAfterTheLayout()
    {
        using var doc = NewPage(width: 220);
        var table = new TableElement().SetColumnWidths(150);
        table.AddRow().AddCell(new Cell("tall") { RowSpan = 2 });
        table.AddRow().AddCell(new Cell([Run("pushed out", "p")]));
        doc.Add(table);

        Assert.Contains("The anchor \"p\" on Table 0 (row 1, cell 0) (run 0) was never placed", Refusal(doc), StringComparison.Ordinal);
    }

    // ── What is ignored ───────────────────────────────────────────────────────────────────────

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Fact]
    public void ARunInAParagraphARendererOfYoursDraws_isIgnored_withNoDestination()
    {
        using var doc = NewPage();
        doc.Add(new Hider(new ParagraphRenderer(Anchored(5, 2, "hidden"))));

        var pdf = LinkSupport.Save(doc);

        Assert.Empty(Dests(pdf));
        Assert.DoesNotContain("/Dests", System.Text.Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
    }

    // The document places the renderer it was given and reads nothing inside a renderer of yours, so
    // a table held there reports no run, as a paragraph held there reports none.
    [Fact]
    public void ARunInATableARendererOfYoursDraws_isIgnored_withNoDestination()
    {
        using var doc = NewPage(width: 220);
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        table.AddRow().AddCell(new Cell([Run("hidden word", "hidden")]));
        doc.Add(new Hider(new Rendering.Table.TableRenderer(table)));

        var pdf = LinkSupport.Save(doc);

        Assert.Empty(Dests(pdf));
        Assert.DoesNotContain("/Dests", System.Text.Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
    }

    [Fact]
    public void ARunInAListARendererOfYoursDraws_isIgnored_withNoDestination()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new Hider(new ListRenderer(new ListElement().Add(new ListItem([Run("hidden word", "hidden")])))));

        var pdf = LinkSupport.Save(doc);

        Assert.Empty(Dests(pdf));
        Assert.DoesNotContain("/Dests", System.Text.Encoding.Latin1.GetString(pdf), StringComparison.Ordinal);
    }

    // The content renderer of a list entry is laid out again by every call, and what it kept from
    // an earlier call is not what this call placed. An entry whose marker fits and whose text does
    // not is placed here without its text, so an anchored run on the text has no line, whatever an
    // earlier, taller area let the same renderer place. A context you build lays the list out as it
    // was laid out before an entry moved to the next page, which is how an entry stays where it falls.
    [Fact]
    public void ARunInAnEntryWhoseTextTheAreaLeavesOut_isNotReportedFromAnEarlierLayout()
    {
        var small = new TextStyle { Font = VellumPdf.Fonts.Standard14.Courier, FontSize = 8 };
        var tall = new TextStyle { Font = VellumPdf.Fonts.Standard14.Courier, FontSize = 40 };
        var list = new ListElement().Add(new ListItem([new TextRun("big", tall) { Anchor = "r" }]) { Style = small });
        var renderer = new ListRenderer(list);
        var sink = new PlacementSink();
        sink.Enter(renderer, 0);

        var roomy = renderer.Layout(new LayoutContext(new LayoutBox(0, 0, 200, 300)));
        ((IPlacementSource)renderer).ReportPlacements(sink);
        Assert.Equal(LayoutResult.Outcome.Full, roomy.Status);
        Assert.Contains(sink.Placements, p => p.Anchor == "r");

        // 20 points hold the 9.6 point marker line and not the 48 point line of the text.
        var narrow = renderer.Layout(new LayoutContext(new LayoutBox(0, 0, 200, 20)));
        var after = new PlacementSink();
        after.Enter(renderer, 0);
        ((IPlacementSource)renderer).ReportPlacements(after);

        Assert.NotEqual(LayoutResult.Outcome.Nothing, narrow.Status);
        Assert.DoesNotContain(after.Placements, p => p.Anchor == "r");
    }

    // ── A moved element reports once, on the page it lands on ─────────────────────────────────

    [Fact]
    public void AnElementKeptWhole_reportsItsRunOnceOnItsFinalPage()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph(Words(100, 109), C));

        // Ten lines left on the page's 13: a four-line paragraph kept together still fits there, a
        // twelve-line one is moved whole to the next page.
        doc.Add(new Paragraph(
        [
            new TextRun(Words(0, 7), C),
            new TextRun(Words(7, 8), C) { Anchor = "moved" },
            new TextRun(Words(8, 12), C),
        ])
        { KeepTogether = true });

        Assert.Equal(new Dest(1, Top(7)), Where(doc, "moved"));
    }

    [Fact]
    public void AHeadingKeptWithTheNext_whichMoves_reportsItsRunOnceOnItsFinalPage()
    {
        using var doc = NewPage();
        doc.Add(new Paragraph(Words(100, 112), C));
        doc.Add(new Heading([Run(Words(0, 1)), Run(Words(1, 2), "h")]) { KeepWithNext = true, KeepTogether = true });
        doc.Add(new Paragraph(Words(200, 203), C));

        // The heading is two lines and one line is left, so it moves whole, and its run with it.
        Assert.Equal(new Dest(1, Top(1)), Where(doc, "h"));
    }

    // ── A line the layout placed and the drawing left out ─────────────────────────────────────

    [Fact]
    public void ARunOnALineTheDrawingLeavesOutOfAListEntry_isNamedAsNeverPlaced()
    {
        var run = Run("word", "gone");
        var box = new LayoutBox(0, 0, 10, 10);
        List<(int, ParagraphRenderer.PlacedRunAnchor)> placed =
        [
            (0, new ParagraphRenderer.PlacedRunAnchor(run, "kept", 2, box)),
            (1, new ParagraphRenderer.PlacedRunAnchor(run, "gone", 5, box)),
        ];

        // Entry 1 was laid out with lines 3 to 6 and drawn with lines 3 to 5: line 5 is gone.
        Assert.Equal("gone", ListRenderer.FirstNotDrawn(placed, 1, drawn: true, start: 3, end: 5));
        Assert.Null(ListRenderer.FirstNotDrawn(placed, 1, drawn: true, start: 3, end: 6));

        // An entry drawn without its text keeps none of its runs.
        Assert.Equal("gone", ListRenderer.FirstNotDrawn(placed, 1, drawn: false, start: 0, end: 0));

        // Another entry's runs are not read.
        Assert.Null(ListRenderer.FirstNotDrawn(placed, 2, drawn: false, start: 0, end: 0));
    }

    [Fact]
    public void ARunOnALineTheDrawingLeavesOut_isNamedOnlyWhenThePlanHoldsItInThatItem()
    {
        // With the refusal made to return nothing, no other test in this assembly fails, so the
        // filter is pinned where it is decided. The plan holds the run in the item the document added.
        var run = Run("word", "gone");
        var held = new ListItem([run]);
        var copy = new ListItem([run]);
        var plan = NavigationPlan.Build([new ListRenderer(new ListElement().Add(held))]);
        var box = new LayoutBox(0, 0, 10, 10);
        List<(int, ParagraphRenderer.PlacedRunAnchor)> placed = [(0, new ParagraphRenderer.PlacedRunAnchor(run, "gone", 5, box))];

        Assert.Equal("gone", ListRenderer.FirstNotDrawn(placed, 0, drawn: true, start: 3, end: 5, plan, held));

        // The same run in an item the plan does not hold it in is a copy, and a copy is ignored.
        Assert.Null(ListRenderer.FirstNotDrawn(placed, 0, drawn: true, start: 3, end: 5, plan, copy));

        // A name the plan does not hold at all is ignored too.
        var other = Run("word", "other");
        List<(int, ParagraphRenderer.PlacedRunAnchor)> elsewhere = [(0, new ParagraphRenderer.PlacedRunAnchor(other, "other", 5, box))];
        Assert.Null(ListRenderer.FirstNotDrawn(elsewhere, 0, drawn: true, start: 3, end: 5, plan, held));
    }

    [Fact]
    public void TheListEntryRefusal_readsOnlyTheRunsThePlanHoldsInTheItem()
    {
        // No document reaches this refusal, so it is called as the drawing calls it. The same
        // placement is refused for the item the plan holds the run in, and ignored for a copy:
        // a call that leaves out the plan and the item refuses both.
        var run = Run("word", "gone");
        var held = new ListItem([run]);
        var copy = new ListItem([run]);
        var plan = NavigationPlan.Build([new ListRenderer(new ListElement().Add(held))]);
        var box = new LayoutBox(0, 0, 10, 10);
        var content = new ParagraphRenderer(new Paragraph("x", C));

        ListRenderer Renderer() => new(new ListElement().Add(held))
        {
            _runAnchors = [(0, new ParagraphRenderer.PlacedRunAnchor(run, "gone", 5, box))],
        };

        using var pdf = new PdfDocument();
        var layout = ListLayoutRun.Begin(pdf, out var previous);
        try
        {
            layout.Navigation = plan;
            var ex = Assert.Throws<InvalidOperationException>(
                () => Renderer().RefuseRunAnchorsNotDrawn(
                    0, held, content, LayoutResult.Outcome.Nothing, withoutText: false));
            Assert.Contains("\"gone\"", ex.Message, StringComparison.Ordinal);

            Renderer().RefuseRunAnchorsNotDrawn(
                0, copy, content, LayoutResult.Outcome.Nothing, withoutText: false);
        }
        finally
        {
            ListLayoutRun.End(previous);
        }
    }
}
