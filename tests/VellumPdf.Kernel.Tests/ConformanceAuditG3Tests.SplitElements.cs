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
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;
using LayoutDocument = VellumPdf.Layout.Document;
using TextRun = VellumPdf.Layout.Elements.TextRun;

namespace VellumPdf.Kernel.Tests;

// A paragraph, heading or Preformatted block that a page end splits is one structure element (#285).
public sealed partial class ConformanceAuditG3Tests
{
    private static string Lines(int count) => string.Join('\n', Enumerable.Range(1, count).Select(i => "line" + i));

    private static TextStyle Body(FontReference font, double size = 11) => new() { FontRef = font, FontSize = size };

    private static byte[] Small(PdfConformance claim, Action<LayoutDocument, FontReference> fill) =>
        Save(G3Fixtures.Probe(claim, (doc, font) =>
        {
            doc.PageSize = new PdfRectangle(0, 0, 220, 100);
            doc.Margins = new EdgeInsets(10);
            fill(doc, font);
        }));

    private static void Passes(PdfConformance claim, byte[] bytes) =>
        Assert.Empty(VeraPdfFailures(claim == PdfConformance.PdfUA1 ? "ua1" : "2a", bytes));

    // The element has one content item on each page of the range, in page order, and its text is the
    // text of the lines.
    private static void SpansPages(Pdf pdf, Scan scan, Elem element, int first, int last, int lines)
    {
        var sequences = SequencesOf(scan, element);
        Assert.Equal(Enumerable.Range(first, last - first + 1), sequences.Select(s => s.Page));
        Assert.Equal(first, element.Page);
        var text = TextOfAll(pdf, scan, element).Replace(" ", "");
        Assert.Equal(Lines(lines).Replace("\n", ""), text);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void AParagraphOverSeveralPages_isOneP(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(new Paragraph(Lines(40), Body(font))));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount >= 3, "the fixture has to split twice");
        var p = Assert.Single(structure.Document.Children);
        Assert.Equal("P", p.Type);
        SpansPages(pdf, scan, p, 0, pdf.Reader.PageCount - 1, 40);
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void AHeadingOverSeveralPages_isOneHn(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(new Heading(Lines(20), Body(font)) { Level = 0 }));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount >= 3);
        var h = Assert.Single(structure.Document.Children);
        Assert.Equal("H1", h.Type);
        SpansPages(pdf, scan, h, 0, pdf.Reader.PageCount - 1, 20);
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void APreformattedBlockOverSeveralPages_isOneP(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, _) => doc.Add(new Preformatted(
            Lines(25),
            Body(doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("LiberationMono-Regular.ttf")), 10))));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount >= 3);
        var p = Assert.Single(structure.Document.Children);
        SpansPages(pdf, scan, p, 0, pdf.Reader.PageCount - 1, 25);
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void ANoteBlockOverSeveralPages_isADivOfOnePPerParagraph(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(
            new NoteBlock().Add(Lines(9), Body(font)).Add(Lines(9), Body(font))));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount >= 3);
        var div = Assert.Single(structure.Document.Children);
        Assert.Equal("Div", div.Type);
        Assert.Equal(["P", "P"], div.Children.Select(c => c.Type));
        Assert.All(div.Children, c => Assert.Equal(Lines(9).Replace("\n", ""), TextOfAll(pdf, scan, c).Replace(" ", "")));
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    // Many pages: still one element, with one content item for each page and no more.
    [Fact]
    public void AParagraphOverManyPages_holdsOneItemForEachPage()
    {
        var bytes = Small(PdfConformance.PdfA2a, (doc, font) => doc.Add(new Paragraph(Lines(1200), Body(font))));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount >= 200);
        var p = Assert.Single(structure.Document.Children);
        Assert.Equal(pdf.Reader.PageCount, p.Kids.Count);
        Assert.Equal(2, structure.All.Count);
        MatchContentToStructure(pdf, scan, structure);
    }

    // Two elements that split keep their order, and a heading that keeps with a paragraph that splits
    // and a paragraph that cannot be kept whole are one element each.
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void SplitElementsKeepTheirOrder_alsoUnderTheKeepRules(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) =>
        {
            doc.Add(new Paragraph(Lines(10), Body(font)));
            doc.Add(new Heading("title", Body(font)) { Level = 0, KeepWithNext = true });
            doc.Add(new Paragraph(Lines(12), Body(font)) { KeepTogether = true });
            doc.Add(new Paragraph(Lines(10), Body(font)) { MinLinesBeforeBreak = 2, MinLinesAfterBreak = 2 });
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.Equal(["P", "H1", "P", "P"], structure.Document.Children.Select(c => c.Type));
        Assert.All(structure.Document.Children, c => Assert.Empty(c.Children));
        var pages = structure.Document.Children.SelectMany(c => SequencesOf(scan, c).Select(s => s.Page)).ToList();
        Assert.Equal(pages.Order(), pages);
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    // A list is tagged for each page, as it was: the parts of an item's paragraph stay elements of
    // their own, each in the LBody of its page.
    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void AnItemThatSplitsOverThreePages_keepsOnePInEachLBody(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) =>
        {
            var list = new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = Body(font) };
            list.Add(Lines(20), Body(font));
            doc.Add(list);
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount >= 3);
        var bodies = structure.OfType("LBody").ToList();
        Assert.Equal(pdf.Reader.PageCount, bodies.Count);
        Assert.All(bodies, b => Assert.Single(Assert.Single(b.Children).Kids));
        MatchContentToStructure(pdf, scan, structure);
        Passes(claim, bytes);
    }

    [Theory]
    [MemberData(nameof(TaggedClaimData))]
    public void ASplitParagraphHasOneLang(PdfConformance claim)
    {
        var bytes = Small(claim, (doc, font) => doc.Add(new Paragraph(Lines(20), Body(font)) { Language = "nl-NL" }));
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);

        Assert.True(pdf.Reader.PageCount > 1);
        Assert.Equal("nl-NL", LangOf(Assert.Single(structure.Document.Children)));
        Passes(claim, bytes);
    }

    // Under PDF/UA-1 a linked paragraph writes its own content and its Link elements into the one P.
    [Fact]
    public void ALinkedParagraphThatSplits_isOnePHoldingItsLinks()
    {
        var bytes = Small(PdfConformance.PdfUA1, (doc, font) => doc.Add(new Paragraph(
            [
                new TextRun("before ", Body(font)),
                new TextRun(Lines(20), new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.org/" }),
            ])));
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        var p = Assert.Single(structure.Document.Children);
        Assert.Equal("P", p.Type);
        Assert.True(pdf.Reader.PageCount >= 3);
        Assert.All(p.Children, c => Assert.Equal("Link", c.Type));
        // One Link for each page, in page order.
        Assert.Equal(Enumerable.Range(0, pdf.Reader.PageCount), p.Children.Select(c => Assert.Single(SequencesOf(scan, c)).Page));
        MatchContentToStructure(pdf, scan, structure);
        Passes(PdfConformance.PdfUA1, bytes);
    }

    // The pieces take two code paths into the one P where only some of them hold a link.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkOnOnePageOfASplitParagraph_standsInTheOneP(bool linkFirst)
    {
        var bytes = Small(PdfConformance.PdfUA1, (doc, font) =>
        {
            var linked = new TextStyle { FontRef = font, FontSize = 11, LinkUri = "https://example.org/" };
            TextRun[] runs = linkFirst
                ? [new TextRun("linked\n", linked), new TextRun(Lines(19), Body(font))]
                : [new TextRun(Lines(19) + "\n", Body(font)), new TextRun("linked", linked)];
            doc.Add(new Paragraph(runs));
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        var p = Assert.Single(structure.Document.Children);
        var link = Assert.Single(p.Children);
        Assert.Equal("Link", link.Type);
        var last = pdf.Reader.PageCount - 1;
        Assert.True(last >= 2);
        var linkPage = Assert.Single(SequencesOf(scan, link)).Page;
        Assert.Equal(linkFirst ? 0 : last, linkPage);
        Assert.Equal(Enumerable.Range(0, last + 1), SequencesOf(scan, p).Select(s => s.Page).Append(linkPage).Distinct().Order());
        MatchContentToStructure(pdf, scan, structure);
        Passes(PdfConformance.PdfUA1, bytes);
    }

    // One renderer placed twice is two placements, and so two elements.
    [Fact]
    public void ARendererAddedTwice_isOneElementForEachPlacement()
    {
        var bytes = Small(PdfConformance.PdfA2a, (doc, font) =>
        {
            var renderer = new ParagraphRenderer(new Paragraph(Lines(12), Body(font)));
            doc.Add(renderer);
            doc.Add(renderer);
        });
        using var pdf = new Pdf(bytes);
        var (scan, structure) = Read(pdf);

        Assert.Equal(["P", "P"], structure.Document.Children.Select(c => c.Type));
        Assert.All(structure.Document.Children, c =>
            Assert.Equal(Lines(12).Replace("\n", ""), TextOfAll(pdf, scan, c).Replace(" ", "")));
        MatchContentToStructure(pdf, scan, structure);
    }

    // ── Pieces drawn by hand ────────────────────────────────────────────────────────────────────

    // Six lines, three to a box: the piece that fits and the overflow.
    private static (ParagraphRenderer Split, ParagraphRenderer Overflow) TwoPieces()
    {
        var box = new LayoutBox(10, 10, 180, 40);
        var whole = new ParagraphRenderer(new Paragraph(Lines(6), new TextStyle { Font = Standard14.Helvetica, FontSize = 10 }));
        var result = whole.Layout(new LayoutContext(box));
        Assert.Equal(LayoutResult.Outcome.Partial, result.Status);
        var overflow = (ParagraphRenderer)result.OverflowRenderer!;
        Assert.Equal(LayoutResult.Outcome.Full, overflow.Layout(new LayoutContext(box)).Status);
        return ((ParagraphRenderer)result.SplitRenderer!, overflow);
    }

    private static PdfDocument TaggedKernel() => new() { Tagged = true, Language = "en-US" };

    private static void DrawOn(PdfDocument pdf, ParagraphRenderer piece, PdfPage? page = null)
    {
        page ??= pdf.AddPage(new PdfRectangle(0, 0, 200, 100));
        var canvas = new PdfCanvas(page);
        piece.Draw(new DrawContext(canvas, new LayoutBox(0, 0, 200, 100), new RendererContext(page, pdf), pdf, page));
        canvas.Finish();
    }

    private static int[] ItemsPerElement(PdfDocument document)
    {
        using var pdf = new Pdf(Save(document));
        var (scan, structure) = Read(pdf);
        MatchContentToStructure(pdf, scan, structure);
        return [.. structure.All.Where(e => e.Type == "P").Select(e => SequencesOf(scan, e).Count)];
    }

    [Theory]
    [InlineData("split overflow", new[] { 2 })]
    [InlineData("overflow split", new[] { 1, 1 })]
    [InlineData("split split overflow", new[] { 1, 2 })]
    [InlineData("split overflow overflow", new[] { 2, 1 })]
    public void APieceJoinsOnlyWhenItFollowsTheOneBefore(string order, int[] expected)
    {
        var (split, overflow) = TwoPieces();
        using var document = TaggedKernel();

        foreach (var name in order.Split(' '))
            DrawOn(document, name == "split" ? split : overflow);

        Assert.Equal(expected, ItemsPerElement(document));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void PiecesDrawnOnTwoDocuments_holdNothingOfEachOther(bool interleaved, int elements)
    {
        var (split, overflow) = TwoPieces();
        using var first = TaggedKernel();
        using var second = TaggedKernel();

        DrawOn(first, split);
        if (interleaved) DrawOn(second, split);
        DrawOn(first, overflow);
        if (!interleaved) DrawOn(second, split);
        DrawOn(second, overflow);

        Assert.Equal(elements, ItemsPerElement(first).Length);
        Assert.Equal(elements, ItemsPerElement(second).Length);
    }

    // Such a page takes none of this document's marked content, so the piece keeps the element of
    // its own that it had before #285. The save refuses that element, as for a paragraph that was not
    // split: without a page (#904), or on a page the document does not hold (#851, #905).
    [Theory]
    [InlineData("none")]
    [InlineData("detached")]
    [InlineData("another document's")]
    public void APieceDrawnOnAPageTheDocumentDoesNotHold_doesNotJoin(string which)
    {
        var size = new PdfRectangle(0, 0, 200, 100);
        var (split, overflow) = TwoPieces();
        using var document = TaggedKernel();
        using var other = TaggedKernel();
        DrawOn(document, split);
        var page = which == "detached" ? new PdfPage(size) : other.AddPage(size);
        var canvas = new PdfCanvas(page);
        var context = new DrawContext(canvas, new LayoutBox(0, 0, 200, 100), new RendererContext(page, document),
            document, which == "none" ? null! : page);

        // A piece that joined would throw here for the first two: AddMarkedContent takes no such
        // page. The third would be refused by the save with another message.
        overflow.Draw(context);
        canvas.Finish();

        var refusal = Assert.Throws<InvalidOperationException>(() => Save(document));
        if (which == "none")
        {
            Assert.StartsWith("The P structure element with Mcid 0 has no Page.", refusal.Message, StringComparison.Ordinal);
            return;
        }

        var owner = which == "detached" ? "no document." : "another document.";
        Assert.StartsWith("The P structure element with Mcid 0 has a Page that belongs to " + owner,
            refusal.Message, StringComparison.Ordinal);
    }

    // The element stands where its first part was drawn, also with another drawn between the parts.
    // A Document draws none there; a caller drawing pieces by hand can.
    [Fact]
    public void AnElementDrawnBetweenTheParts_followsTheWholeElement()
    {
        var (split, overflow) = TwoPieces();
        var (between, _) = TwoPieces();
        using var document = TaggedKernel();
        DrawOn(document, split);
        DrawOn(document, between);
        DrawOn(document, overflow);

        using var pdf = new Pdf(Save(document));
        var (scan, structure) = Read(pdf);
        Assert.Equal(["0,2", "1"], structure.Document.Children.Select(c => string.Join(',', SequencesOf(scan, c).Select(s => s.Page))));
        MatchContentToStructure(pdf, scan, structure);
    }

    // A piece joins on the page of the piece before with its canvas, and after a restart on a page
    // that only the element before the restart was on.
    [Theory]
    [InlineData("split A, overflow A", new[] { 2 })]
    [InlineData("split A, overflow B, split B, overflow A", new[] { 2, 2 })]
    public void APieceOnACanvasThatGoesOn_joins(string order, int[] expected)
    {
        var (split, overflow) = TwoPieces();
        using var document = TaggedKernel();
        var pages = new Dictionary<string, (PdfPage Page, PdfCanvas Canvas)>();
        foreach (var name in new[] { "A", "B" })
        {
            var page = document.AddPage(new PdfRectangle(0, 0, 200, 100));
            pages[name] = (page, new PdfCanvas(page));
        }

        foreach (var step in order.Split(", "))
        {
            var (page, canvas) = pages[step[^1..]];
            (step.StartsWith("split", StringComparison.Ordinal) ? split : overflow).Draw(new DrawContext(
                canvas, new LayoutBox(0, 0, 200, 100), new RendererContext(page, document), document, page));
        }

        foreach (var (_, canvas) in pages.Values)
            canvas.Finish();
        Assert.Equal(expected, ItemsPerElement(document));
    }

    // Two canvases on one page both count from MCID 0, which the save refuses, as for two elements.
    [Fact]
    public void TwoCanvasesOnOnePage_areRefusedAtTheSave()
    {
        var (split, overflow) = TwoPieces();
        using var document = TaggedKernel();
        var page = document.AddPage(new PdfRectangle(0, 0, 200, 100));
        DrawOn(document, split, page);
        DrawOn(document, overflow, page);

        Assert.Throws<InvalidOperationException>(() => Save(document));
    }

    // Pages A, B and A again: the third piece starts an element of its own. With A's own canvas the
    // MCIDs go on and the file saves; a new canvas counts from 0, which the save refuses as before #285.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReturnToAnEarlierPage_startsANewElement(bool sameCanvas)
    {
        var box = new LayoutBox(10, 10, 180, 40);
        var whole = new ParagraphRenderer(new Paragraph(Lines(9), new TextStyle { Font = Standard14.Helvetica, FontSize = 10 }));
        var result = whole.Layout(new LayoutContext(box));
        var first = (ParagraphRenderer)result.SplitRenderer!;
        var rest = ((ParagraphRenderer)result.OverflowRenderer!).Layout(new LayoutContext(box));
        var second = (ParagraphRenderer)rest.SplitRenderer!;
        var third = (ParagraphRenderer)rest.OverflowRenderer!;
        Assert.Equal(LayoutResult.Outcome.Full, third.Layout(new LayoutContext(box)).Status);
        using var document = TaggedKernel();
        var a = document.AddPage(new PdfRectangle(0, 0, 200, 100));
        var b = document.AddPage(new PdfRectangle(0, 0, 200, 100));
        var onA = new PdfCanvas(a);
        var onB = new PdfCanvas(b);
        void Draw(ParagraphRenderer piece, PdfCanvas canvas, PdfPage page) => piece.Draw(
            new DrawContext(canvas, new LayoutBox(0, 0, 200, 100), new RendererContext(page, document), document, page));
        Draw(first, onA, a);
        Draw(second, onB, b);
        onB.Finish();
        var again = onA;
        if (!sameCanvas)
        {
            onA.Finish();
            again = new PdfCanvas(a);
        }

        Draw(third, again, a);
        again.Finish();

        if (sameCanvas)
        {
            Assert.Equal([2, 1], ItemsPerElement(document));
            return;
        }

        var refusal = Assert.Throws<InvalidOperationException>(() => Save(document));
        Assert.Contains("claims MCID 0 on a page that the P structure element claims it on too", refusal.Message, StringComparison.Ordinal);
    }
}
