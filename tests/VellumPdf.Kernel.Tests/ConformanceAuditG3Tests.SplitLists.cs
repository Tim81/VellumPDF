// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

// A list that a page end splits is one L, and an item that it splits is one LI with one LBody and
// one P (#285). A small page holds four lines.
public sealed partial class ConformanceAuditG3Tests
{
    private static TextStyle Line(FontReference font) => new() { FontRef = font, FontSize = 11, Leading = 20 };

    // Type(children)@pages of the element's own content.
    private static string Tree(Scan scan, Elem element)
    {
        var kids = element.Children.Count > 0 ? "(" + string.Join(" ", element.Children.Select(c => Tree(scan, c))) + ")" : "";
        var pages = string.Join(",", SequencesOf(scan, element).Select(s => s.Page));
        return element.Type + kids + (pages.Length > 0 ? "@" + pages : "");
    }

    // An item with a label on page `label` and its text on the pages of `text`.
    private static string Item(int label, params int[] text) =>
        $"LI(Lbl(P@{label}) LBody(P@{string.Join(",", text.Length > 0 ? text : [label])}))";

    private static string ListOf(params string[] items) => "L(" + string.Join(" ", items) + ")";

    private static ListElement Numbered(TextStyle style, params string[] items)
    {
        var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style };
        foreach (var item in items)
            list.Add(item, style);
        return list;
    }

    private static void AssertTrees(PdfConformance claim, byte[] bytes, params string[] expected)
    {
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);
        Assert.Equal(expected, structure.Document.Children.Select(c => Tree(scan, c)));
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void AListSplitBetweenItems_isOneL(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(
            Numbered(Line(font), [.. Enumerable.Range(1, 10).Select(i => "item" + i)])));

        AssertTrees(claim, bytes, ListOf(
            Item(0), Item(0), Item(0), Item(0), Item(1), Item(1), Item(1), Item(1), Item(2), Item(2)));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void AnItemSplitOverTwoPages_isOneLI(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(Numbered(Line(font), Lines(6))));

        AssertTrees(claim, bytes, ListOf(Item(0, 0, 1)));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void AnItemSplitOverThreePages_isOneLI(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(Numbered(Line(font), "a", Lines(8), "b")));

        AssertTrees(claim, bytes, ListOf(Item(0), Item(0, 0, 1, 2), Item(2)));
    }

    // One page ends a split item and starts another.
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void TwoItemsThatSplit_areOneLIEach(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(Numbered(Line(font), Lines(6), Lines(6))));

        AssertTrees(claim, bytes, ListOf(Item(0, 0, 1), Item(1, 1, 2)));
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void ADrawnNestedItemThatSplits_isOneLIOfTheFlatList(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) =>
        {
            doc.DrawNestedListLevels = true;
            var style = Line(font);
            var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style };
            list.Add(new ListItem("top", style)
                .AddChild(new ListItem("child", style))
                .AddChild(new ListItem(Lines(6), style)));
            doc.Add(list);
        });

        AssertTrees(claim, bytes, ListOf(Item(0), Item(0), Item(0, 0, 1)));
    }

    // With the setting off the third level is not drawn.
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void ASecondLevelItemThatSplitsWithTheSettingOff_isOneLI(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) =>
        {
            var style = Line(font);
            var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style };
            list.Add(new ListItem("top", style)
                .AddChild(new ListItem(Lines(6), style).AddChild(new ListItem("deeper", style))));
            doc.Add(list);
        });

        AssertTrees(claim, bytes, ListOf(Item(0), Item(0, 0, 1)));
    }

    // The caption is the first kid of the one L.
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void ACaptionedListThatSplits_hasOneCaptionFirst(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) =>
        {
            var style = Line(font);
            var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style, Caption = new Caption("cap") };
            list.Add(Lines(8), style);
            doc.Add(list);
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        var list = Assert.Single(structure.Document.Children);
        Assert.Equal(["Caption", "LI"], list.Children.Select(c => c.Type));
        Assert.Single(structure.OfType("LI"));
        Assert.Single(structure.OfType("LBody"));
        Assert.Single(structure.OfType("Lbl"));
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    // A marker drawn as a path is an artifact, so the item has no Lbl on any page (#898).
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void APathMarkedItemThatSplits_isOneLIWithoutLbl(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, _) =>
        {
            var cut = Line(doc.UseTrueTypeFont(AsciiOnlyFont.Cut(EmbeddedFontFixtures.Load("DejaVuSans.ttf"))));
            var list = new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = cut };
            list.Add(Lines(10), cut);
            doc.Add(list);
        });

        AssertTrees(claim, bytes, "L(LI(LBody(P@0,1,2)))");
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void TheKeepRulesLeaveOneL(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) =>
        {
            var style = Line(font);
            doc.Add(new Heading("h", style) { Level = 0, KeepWithNext = true });
            var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = style, KeepTogether = true, KeepWithNext = true };
            list.Add(Lines(8), style);
            doc.Add(list);
            doc.Add(new Paragraph("after", style));
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.Equal(["H1", "L", "P"], structure.Document.Children.Select(c => c.Type));
        Assert.Single(structure.OfType("LI"));
        Assert.Single(structure.OfType("LBody"));
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    // A renderer of the caller's passes the list's pieces on, or wraps each of them again. The
    // document then lays the list out as its twin, whose pieces share the elements too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListThatACallersRendererLaysOut_isOneL(bool wrapThePieces)
    {
        var bytes = Small(PdfConformance.PdfA2a, (doc, font) =>
        {
            var renderer = new ListRenderer(Numbered(Line(font), "a", Lines(8), "b"));
            doc.Add(new Passing(renderer, wrapThePieces));
        });

        AssertTrees(PdfConformance.PdfA2a, bytes, ListOf(Item(0), Item(0, 0, 1, 2), Item(2)));
    }

    private sealed class Passing(IRenderer inner, bool wrap) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context)
        {
            var result = inner.Layout(context);
            return wrap && result.Status == LayoutResult.Outcome.Partial
                ? LayoutResult.Partial(
                    result.OccupiedArea!.Value, new Passing(result.SplitRenderer!, wrap), new Passing(result.OverflowRenderer!, wrap))
                : result;
        }

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Fact]
    public void AListRendererAddedTwice_isOneLForEachPlacement()
    {
        var bytes = Small(PdfConformance.PdfA2a, (doc, font) =>
        {
            var renderer = new ListRenderer(Numbered(Line(font), Lines(6)));
            doc.Add(renderer);
            doc.Add(renderer);
        });

        // Six lines, then six more from the third line of the second page.
        AssertTrees(PdfConformance.PdfA2a, bytes, ListOf(Item(0, 0, 1)), ListOf(Item(1, 1, 2)));
    }

    // Under PDF/UA-1 the Links of a split item's text stand in its one P.
    [Fact]
    public void ALinkedItemThatSplits_hasOnePHoldingItsLinks()
    {
        var bytes = Small(PdfConformance.PdfUA1, (doc, font) =>
        {
            var link = new TextStyle { FontRef = font, FontSize = 11, Leading = 20, LinkUri = "https://example.org/" };
            var list = new ListElement(ListStyle.Unordered) { DefaultStyle = Line(font) };
            list.Add(Lines(8), link);
            doc.Add(list);
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        var p = Assert.Single(Assert.Single(structure.OfType("LBody")).Children);
        Assert.Equal(["Link", "Link"], p.Children.Select(c => c.Type));
        MatchContentToStructure(pdf, scan, structure);
        Passes(PdfConformance.PdfUA1, bytes);
    }

    // Pieces drawn by hand: a piece joins only when it follows the piece drawn before it.
    [Theory]
    [InlineData("split overflow", 1, 1)]
    [InlineData("overflow split", 2, 2)]
    [InlineData("split split overflow", 2, 2)]
    public void AListPieceJoinsOnlyWhenItFollowsTheOneBefore(string order, int lists, int bodies)
    {
        var box = new LayoutBox(10, 10, 180, 40);
        var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 10 };
        var result = new ListRenderer(Numbered(style, Lines(6))).Layout(new LayoutContext(box));
        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);
        var split = result.SplitRenderer!;
        var overflow = result.OverflowRenderer!;
        Assert.Equal(LayoutResult.Outcome.Full, overflow.Layout(new LayoutContext(box)).Status);
        using var document = TaggedKernel();

        foreach (var name in order.Split(' '))
        {
            var page = document.AddPage(new PdfRectangle(0, 0, 200, 100));
            var canvas = new PdfCanvas(page);
            (name == "split" ? split : overflow).Draw(
                new DrawContext(canvas, box, new RendererContext(page, document), document, page));
            canvas.Finish();
        }

        using var pdf = new Pdf(Save(document));
        var (scan, structure) = Read(pdf);
        Assert.Equal(lists, structure.OfType("L").Count());
        Assert.Equal(bodies, structure.OfType("LBody").Count());
        MatchContentToStructure(pdf, scan, structure);
    }

    // Pages A, B and A again with a new canvas: Draw works, and the save refuses the MCIDs that both
    // canvases count from 0, as it did before #285.
    [Fact]
    public void AListPageUsedAgainWithAnotherCanvas_isRefusedAtTheSaveOnly()
    {
        var box = new LayoutBox(10, 10, 180, 40);
        var style = new TextStyle { Font = Standard14.Helvetica, FontSize = 10 };
        var result = new ListRenderer(Numbered(style, Lines(9))).Layout(new LayoutContext(box));
        var first = result.SplitRenderer!;
        var rest = result.OverflowRenderer!.Layout(new LayoutContext(box));
        var second = rest.SplitRenderer!;
        var third = rest.OverflowRenderer!;
        Assert.Equal(LayoutResult.Outcome.Full, third.Layout(new LayoutContext(box)).Status);
        using var document = TaggedKernel();
        var a = document.AddPage(new PdfRectangle(0, 0, 200, 100));
        var b = document.AddPage(new PdfRectangle(0, 0, 200, 100));

        foreach (var (piece, page) in new[] { (first, a), (second, b), (third, a) })
        {
            var canvas = new PdfCanvas(page);
            piece.Draw(new DrawContext(canvas, box, new RendererContext(page, document), document, page));
            canvas.Finish();
        }

        var refusal = Assert.Throws<InvalidOperationException>(() => Save(document));
        Assert.Contains("MCID 0", refusal.Message, StringComparison.Ordinal);
    }
}
