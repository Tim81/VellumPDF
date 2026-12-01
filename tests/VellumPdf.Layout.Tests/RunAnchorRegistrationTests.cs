// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.Layout.Rendering.Table;
using static VellumPdf.Layout.Tests.NoteBlockSupport;
using static VellumPdf.Layout.Tests.RunAnchorSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A run's name is registered once, in the element the save finds the run in, and the destination
/// and the label of a page reference both read that registration (#719). A copy of the run in
/// another element is ignored, whoever draws it and in whatever order. The same element drawn
/// by a renderer of yours and by the document is one registration, and its first line in drawing
/// order is the destination.
/// </summary>
public sealed class RunAnchorRegistrationTests
{
    // Draws nothing, takes a 12 pt box and continues with the renderer it was given.
    private sealed class Banner(IRenderer rest) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var area = context.Area;
            return LayoutResult.Partial(new LayoutBox(area.X, area.Y, area.Width, 12), new Piece(), rest);
        }

        public void Draw(DrawContext context) { }

        private sealed class Piece : IRenderer
        {
            public LayoutResult Layout(LayoutContext context) =>
                LayoutResult.Full(new LayoutBox(context.Area.X, context.Area.Y, context.Area.Width, 12));

            public void Draw(DrawContext context) { }
        }
    }

    private sealed class Hider(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    private static TextRun R(string name = "s") => new("#s_ w", C) { Anchor = name };

    private static TextStyle LinkTo(string name) =>
        new() { Font = VellumPdf.Fonts.Standard14.Courier, FontSize = 10, LinkAnchor = name };

    private static Paragraph PageOf(string name) => new([new TextRun("on page ", C), TextRun.PageReference(name, C)]);

    private static TableElement TableOf(params Cell[] cells)
    {
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        foreach (var cell in cells) table.AddRow().AddCell(cell);
        return table;
    }

    private static Cell CellOf(TextRun run) => new([run]) { Padding = new EdgeInsets(0) };

    private static Paragraph Long(TextRun run, int before, int after) => new(
    [
        new TextRun(string.Concat(Enumerable.Range(0, before).Select(k => "w" + k + " ")), C),
        run,
        new TextRun(" " + string.Concat(Enumerable.Range(0, after).Select(k => "v" + k + " ")), C),
    ]);

    // The page label the page reference on the first page prints.
    private static string Label(byte[] pdf) =>
        PagePlacements(pdf)[0].Single(t => t.Text.Length > 0 && t.Text.All(char.IsAsciiDigit)).Text;

    private static void AssertRegistered(byte[] pdf, string name, Dest at)
    {
        Assert.Equal([name], Dests(pdf).Keys.ToArray());
        Assert.Equal(at, Dests(pdf)[name]);

        // The label is the one the destination's page prints, because both read the registration.
        Assert.Equal((at.Page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Label(pdf));
    }

    // ── A run instance that the plan holds in one element and a renderer of yours draws in another ──

    private static IRenderer Hidden(string kind, TextRun r) => kind switch
    {
        "paragraph" => new Banner(new ParagraphRenderer(new Paragraph([new TextRun("hidden ", C), r]))),
        "cell" => new Banner(new TableRenderer(TableOf(CellOf(r)))),
        "item" => new Banner(new ListRenderer(new ListElement().Add(new ListItem([r])))),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static void AddDirect(Document doc, string kind, TextRun r)
    {
        switch (kind)
        {
            case "paragraph": doc.Add(new Paragraph([new TextRun("direct ", C), r])); break;
            case "cell": doc.Add(TableOf(CellOf(r))); break;
            case "item": doc.Add(new ListElement().Add(new ListItem([r]))); break;
            case "heading": doc.Add(new Heading([new TextRun("direct ", C), r])); break;
            case "note":
                var block = new NoteBlock();
                block.Add(new Paragraph([new TextRun("direct ", C), r]));
                doc.Add(block);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    [Theory]
    [InlineData("paragraph", "paragraph")]
    [InlineData("paragraph", "cell")]
    [InlineData("paragraph", "item")]
    [InlineData("paragraph", "heading")]
    [InlineData("paragraph", "note")]
    [InlineData("cell", "paragraph")]
    [InlineData("cell", "cell")]
    [InlineData("cell", "heading")]
    [InlineData("item", "paragraph")]
    [InlineData("item", "item")]
    [InlineData("item", "note")]
    public void ARunAlsoDrawnByARendererOfYours_isRegisteredWhereTheDocumentAddedIt(string hidden, string direct)
    {
        var r = R();
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(Hidden(hidden, r));
        doc.Add(new PageBreak());
        AddDirect(doc, direct, r);

        // The hidden copy is on the second page, the element that holds the run on the third.
        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(2, Top(0)));
    }

    [Fact]
    public void ALinkToARunAlsoDrawnByARendererOfYours_goesToTheElementTheDocumentAdded()
    {
        var r = R();
        using var doc = NewPage(width: 220);
        doc.Add(new Paragraph([new TextRun("go", LinkTo("s"))]));
        doc.Add(Hidden("paragraph", r));
        doc.Add(new PageBreak());
        AddDirect(doc, "paragraph", r);

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(new Dest(2, Top(0)), Dests(pdf)["s"]);
        Assert.Equal(["s"], LinkSupport.Links(pdf).Select(l => l.Dest).Distinct().ToArray());
    }

    [Fact]
    public void ARunInAHiderThatSplits_isIgnoredWhereverTheRunIsOnThePieceItReports()
    {
        // The paragraph splits, so the document places and reports its pieces; r is on word 3.
        var r = R();
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Hider(new ParagraphRenderer(Long(r, 3, 200))));
        doc.Add(new PageBreak());
        AddDirect(doc, "paragraph", r);

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(["s"], Dests(pdf).Keys.ToArray());
        AssertAt(pdf, "s", "direct #s_");
        Assert.Equal((Dests(pdf)["s"].Page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Label(pdf));
    }

    [Fact]
    public void ARunInAHiderThatSplitsLate_isIgnoredAsOneOnTheFirstPieceIs()
    {
        var r = R();
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Hider(new ParagraphRenderer(Long(r, 150, 40))));
        doc.Add(new PageBreak());
        AddDirect(doc, "paragraph", r);

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "s", "direct #s_");
        Assert.Equal((Dests(pdf)["s"].Page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Label(pdf));
    }

    [Fact]
    public void ADirectCopyDrawnFirst_keepsItsDestination_whenARendererOfYoursDrawsTheRunLater()
    {
        var r = R();
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        AddDirect(doc, "paragraph", r);
        doc.Add(new PageBreak());
        doc.Add(Hidden("paragraph", r));

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(["s"], Dests(pdf).Keys.ToArray());
        AssertAt(pdf, "s", "direct #s_");
    }

    // ── A name that a hidden run shares with something the document holds ──────────────────────

    [Fact]
    public void AParagraphThatSharesTheNameOfAHiddenCell_isWhatAPageReferencePrints()
    {
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("a0"));
        doc.Add(new Banner(new TableRenderer(TableOf(
            CellOf(new TextRun("#a0_ w", C) { Anchor = "a0" }),
            CellOf(new TextRun("#a1_ w", C) { Anchor = "a1" }),
            CellOf(new TextRun("#a2_ w", C) { Anchor = "a2" })))));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("#a0_ para", C) { Anchor = "a0" });

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "a0", "#a0_ para");
        AssertRegistered(pdf, "a0", new Dest(2, Top(0)));
    }

    [Fact]
    public void AParagraphThatSharesTheNameOfAHiddenSplitTable_isWhatAPageReferencePrints()
    {
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        for (var i = 0; i < 30; i++)
            table.AddRow().AddCell(CellOf(new TextRun("#ht" + i + "_ w", C) { Anchor = "ht" + i }));
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("ht0"));
        doc.Add(new Hider(new TableRenderer(table)));
        doc.Add(new Paragraph("#ht0_ para", C) { Anchor = "ht0" });

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "ht0", "#ht0_ para");
        Assert.Equal(["ht0"], Dests(pdf).Keys.ToArray());
        Assert.Equal((Dests(pdf)["ht0"].Page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Label(pdf));
    }

    [Fact]
    public void AParagraphThatSharesTheNameOfAHiddenParagraphRun_isWhatAPageReferencePrints()
    {
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("b0"));
        doc.Add(new Banner(new ParagraphRenderer(
            new Paragraph([new TextRun("hidden ", C), new TextRun("#b0_ w", C) { Anchor = "b0" }]))));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("#b0_ para", C) { Anchor = "b0" });

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "b0", "#b0_ para");
        AssertRegistered(pdf, "b0", new Dest(2, Top(0)));
    }

    [Fact]
    public void AParagraphThatSharesTheNameOfAHiddenListRun_isWhatAPageReferencePrints()
    {
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("l0"));
        doc.Add(new Banner(new ListRenderer(new ListElement().Add(new ListItem([new TextRun("#l0_ w", C) { Anchor = "l0" }])))));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph("#l0_ para", C) { Anchor = "l0" });

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "l0", "#l0_ para");
        AssertRegistered(pdf, "l0", new Dest(2, Top(0)));
    }

    [Fact]
    public void ARunThatSharesTheNameOfAHiddenRunOfAnotherInstance_isRegisteredAndNotTheCopy()
    {
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("h0"));
        doc.Add(new Paragraph([new TextRun("go", LinkTo("h0"))]));
        doc.Add(new Banner(new ParagraphRenderer(
            new Paragraph([new TextRun("hidden ", C), new TextRun("#h0_ w", C) { Anchor = "h0" }]))));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph([new TextRun("direct ", C), new TextRun("#h0_ w", C) { Anchor = "h0" }]));

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "h0", "direct #h0_");
        AssertRegistered(pdf, "h0", new Dest(2, Top(0)));
    }

    [Fact]
    public void ARunThatSharesTheNameOfAHiddenElement_isRegisteredAndNotTheElement()
    {
        // The anchor of the hidden paragraph is an element anchor; the name belongs to the run.
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("x"));
        doc.Add(new Banner(new ParagraphRenderer(new Paragraph("hidden #x_", C) { Anchor = "x" })));
        doc.Add(new PageBreak());
        doc.Add(new Paragraph([new TextRun("direct ", C), new TextRun("#x_ w", C) { Anchor = "x" }]));

        var pdf = LinkSupport.Save(doc);

        AssertAt(pdf, "x", "direct #x_");
        AssertRegistered(pdf, "x", new Dest(2, Top(0)));
    }

    [Fact]
    public void AHiddenRunBeforeAParagraphOfTheSameName_leavesTheParagraphItsLine()
    {
        using var doc = NewPage(width: 220);
        doc.Add(new Banner(new ParagraphRenderer(new Paragraph([new TextRun("hidden ", C), new TextRun("#a0_ w", C) { Anchor = "a0" }]))));
        doc.Add(new Paragraph("#a0_ para", C) { Anchor = "a0" });

        var pdf = LinkSupport.Save(doc);

        Assert.Equal(["a0"], Dests(pdf).Keys.ToArray());
        AssertAt(pdf, "a0", "#a0_ para");
    }

    // ── The same element, drawn by a renderer of yours and by the document ─────────────────────

    [Fact]
    public void TheSameParagraphDrawnTwice_isRegisteredOnItsFirstLineInDrawingOrder()
    {
        var p = new Paragraph([new TextRun("both ", C), R()]);
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new ParagraphRenderer(p)));
        doc.Add(new PageBreak());
        doc.Add(p);

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    [Fact]
    public void TheSameListItemInTwoLists_isRegisteredOnItsFirstLineInDrawingOrder()
    {
        var item = new ListItem([R()]);
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new ListRenderer(new ListElement().Add(item))));
        doc.Add(new PageBreak());
        doc.Add(new ListElement().Add(item));

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    [Fact]
    public void TheSameCellInTwoTables_isRegisteredOnItsFirstLineInDrawingOrder()
    {
        var cell = CellOf(R());
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new TableRenderer(TableOf(cell))));
        doc.Add(new PageBreak());
        doc.Add(TableOf(cell));

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    [Fact]
    public void AParagraphThatFitsInARendererOfYours_isNotReported_andTheCopyAddedAfterItIsRegistered()
    {
        var p = new Paragraph([new TextRun("both ", C), R()]);
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Hider(new ParagraphRenderer(p)));
        doc.Add(new PageBreak());
        doc.Add(p);

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    // ── A start renderer of yours: the registered element decides, so a copy of the same element ──

    [Fact]
    public void ALineBeforeTheStartLine_isRegisteredWhereAnotherRendererOfTheSameParagraphDrewIt()
    {
        var p = Long(R(), 0, 80);
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new ParagraphRenderer(p)));
        doc.Add(new PageBreak());
        doc.Add(new ParagraphRenderer(p, 5));

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    [Fact]
    public void ALineBeforeTheStartLine_isRegisteredOnThePieceOfASplitThatDrewIt()
    {
        var p = Long(R(), 0, 200);
        using var doc = NewPage(width: 220);
        doc.Add(new Hider(new ParagraphRenderer(p)));
        doc.Add(new PageBreak());
        doc.Add(new ParagraphRenderer(p, 5));

        Assert.Equal(new Dest(0, Top(0)), Where(doc, "s"));
    }

    [Fact]
    public void ARowBeforeTheStartRow_isRegisteredWhereAnotherRendererOfTheSameTableDrewIt()
    {
        var table = TableOf(CellOf(R()), new Cell("row1") { Padding = new EdgeInsets(0) });
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new TableRenderer(table)));
        doc.Add(new PageBreak());
        doc.Add(new TableRenderer(table, 1));

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    [Fact]
    public void AnItemBeforeTheStartItem_isRegisteredWhereAnotherRendererOfTheSameListDrewIt()
    {
        var list = new ListElement().Add(new ListItem([R()])).Add("item1");
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new ListRenderer(list)));
        doc.Add(new PageBreak());
        doc.Add(new ListRenderer(list, 1));

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }

    [Fact]
    public void ALineBeforeTheStartLine_drawnOnlyByAnotherParagraphsRenderer_isRefusedAfterTheLayout()
    {
        // The hidden paragraph holds the same run instance, but it is not the paragraph the plan holds.
        var r = R();
        var p = Long(r, 0, 80);
        using var doc = NewPage(width: 220);
        doc.Add(new Hider(new ParagraphRenderer(new Paragraph([new TextRun("hidden ", C), r]))));
        doc.Add(new PageBreak());
        doc.Add(new ParagraphRenderer(p, 5));

        var message = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;

        Assert.Contains("was never placed", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARowBeforeTheStartRow_drawnByNoRenderer_isStillRefusedAfterTheLayout()
    {
        var table = TableOf(CellOf(R()), new Cell("row1") { Padding = new EdgeInsets(0) });
        using var doc = NewPage(width: 220);
        doc.Add(new TableRenderer(table, 1));

        Assert.Contains("was never placed", Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message, StringComparison.Ordinal);
    }

    private static ListItem DeepItem(TextRun run, out ListItem top)
    {
        // top > middle > deep: the item that holds the run is on the third level.
        var deep = new ListItem([new TextRun("deep ", C), run]);
        var middle = new ListItem("middle");
        middle.AddChild(deep);
        top = new ListItem("top");
        top.AddChild(middle);
        return deep;
    }

    private static TableElement PushedPast(TextRun run)
    {
        // Row 0's cell spans two rows, so row 1's only cell is pushed past the last column.
        var table = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        table.AddRow().AddCell(new Cell("tall") { RowSpan = 2 });
        table.AddRow().AddCell(CellOf(run));
        return table;
    }

    [Fact]
    public void AnItemBelowTheSecondLevel_drawnByNoRenderer_isRefusedAfterTheLayout()
    {
        DeepItem(R(), out var top);
        using var doc = NewPage(width: 220);
        doc.Add(new ListElement().Add(top));

        var message = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;

        Assert.Contains("was never placed", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemBelowTheSecondLevel_drawnByARendererOfYours_isSavedWithItsDestination()
    {
        // The document's own list draws two levels, so it never draws the item. The list the
        // renderer of yours holds starts at the item and draws it, and that line is the destination.
        var deep = DeepItem(R(), out var top);
        using var doc = NewPage(width: 220);
        doc.Add(new Banner(new ListRenderer(new ListElement().Add(deep))));
        doc.Add(new PageBreak());
        doc.Add(new ListElement().Add(top));

        Assert.Equal(new Dest(1, Top(0)), Dests(LinkSupport.Save(doc))["s"]);
    }

    [Fact]
    public void ACellPushedPastTheLastColumn_drawnByNoRenderer_isRefusedAfterTheLayout()
    {
        using var doc = NewPage(width: 220);
        doc.Add(PushedPast(R()));

        var message = Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc)).Message;

        Assert.Contains("was never placed", message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACellPushedPastTheLastColumn_drawnByARendererOfYours_isSavedWithItsDestination()
    {
        // The same cell instance is the only cell of a row in the table the renderer of yours holds,
        // where it is not pushed, so that table draws it.
        var cell = CellOf(R());
        using var doc = NewPage(width: 220);
        doc.Add(new Banner(new TableRenderer(TableOf(cell))));
        doc.Add(new PageBreak());
        var pushed = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        pushed.AddRow().AddCell(new Cell("tall") { RowSpan = 2 });
        pushed.AddRow().AddCell(cell);
        doc.Add(pushed);

        Assert.Equal(new Dest(1, Top(0)), Dests(LinkSupport.Save(doc))["s"]);
    }

    // A link to a name that only a renderer of yours draws is refused before any layout, as it is
    // for an element anchor on main; the name is written only when nothing links to it.
    [Fact]
    public void ALinkToAnItemBelowTheSecondLevel_drawnByARendererOfYours_isRefusedBeforeTheLayout()
    {
        var deep = DeepItem(R(), out var top);
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new ListRenderer(new ListElement().Add(deep))));
        doc.Add(new PageBreak());
        doc.Add(new ListElement().Add(top));

        Assert.Throws<InvalidOperationException>(() => LinkSupport.Save(doc));

        // Nothing was laid out, so the document saves once the link is gone.
        using var without = NewPage(width: 220);
        var deep2 = DeepItem(R(), out var top2);
        without.Add(new Banner(new ListRenderer(new ListElement().Add(deep2))));
        without.Add(new PageBreak());
        without.Add(new ListElement().Add(top2));
        Assert.Equal(new Dest(1, Top(0)), Dests(LinkSupport.Save(without))["s"]);
    }

    // A cell the document holds is registered whether or not its row span pushes it, so a link to it
    // resolves when a renderer of yours draws it; only an item below the second level is refused.
    [Fact]
    public void ALinkToACellPushedPastTheLastColumn_drawnByARendererOfYours_resolvesToThatLine()
    {
        var cell = CellOf(R());
        using var doc = NewPage(width: 220);
        doc.Add(PageOf("s"));
        doc.Add(new Banner(new TableRenderer(TableOf(cell))));
        doc.Add(new PageBreak());
        var pushed = new TableElement { DefaultCellStyle = C }.SetColumnWidths(150);
        pushed.AddRow().AddCell(new Cell("tall") { RowSpan = 2 });
        pushed.AddRow().AddCell(cell);
        doc.Add(pushed);

        AssertRegistered(LinkSupport.Save(doc), "s", new Dest(1, Top(0)));
    }
}
