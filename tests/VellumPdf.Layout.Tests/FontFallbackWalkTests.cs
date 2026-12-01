// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using Xunit;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The checks the pre-layout walk makes for a style with a fallback chain (#601), element by
/// element. Each refuses before any layout, so the document saves once the claim or the style is
/// changed; a refusal only the draw-time check raised would leave it unsaveable, which is what these
/// rows tell apart.
/// </summary>
public sealed class FontFallbackWalkTests
{
    private static byte[] Bytes(string file) => File.ReadAllBytes(Path.Combine(FontsDir, file));

    private sealed record Fonts(Document Doc, EmbeddedFontHandle Sans, EmbeddedFontHandle Dejavu)
    {
        internal TextStyle Chain() => new() { FontRef = Sans, FallbackFonts = [Dejavu] };
    }

    private static Fonts Setup(PdfConformance claim = PdfConformance.PdfA2u)
    {
        var doc = NewDocument(claim);
        var sans = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        return new Fonts(doc, sans, doc.UseTrueTypeFont(DejaVuBytes));
    }

    // The refusal is raised, names the character and the place, and the same document saves after
    // the claim is lifted, which is the proof it came before any layout.
    private static void RefusedBeforeLayoutThenSaves(Fonts f, string where)
    {
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        Assert.Contains(where, e.Message, StringComparison.Ordinal);
        Assert.Contains("6.2.11.8", e.Message, StringComparison.Ordinal);

        f.Doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    [Fact]
    public void AHeading_IsRefusedBeforeLayout()
    {
        var f = Setup();
        f.Doc.Add(new Heading("a⚹", f.Chain()));
        RefusedBeforeLayoutThenSaves(f, "Heading 0, run 0");
    }

    [Fact]
    public void ANoteBlockParagraph_IsRefusedBeforeLayout()
    {
        var f = Setup();
        f.Doc.Add(new NoteBlock().Add("a⚹", f.Chain()));
        RefusedBeforeLayoutThenSaves(f, "NoteBlock 0 (item 0), run 0");
    }

    [Fact]
    public void AStringListItem_IsRefusedBeforeLayout()
    {
        var f = Setup();
        f.Doc.Add(new ListElement().Add("a⚹", f.Chain()));
        RefusedBeforeLayoutThenSaves(f, "List 0 (item 0)");
    }

    [Fact]
    public void AListItemBuiltFromRuns_IsRefusedBeforeLayout()
    {
        var f = Setup();
        f.Doc.Add(new ListElement().Add(new ListItem([new TextRun("a⚹", f.Chain())])));
        RefusedBeforeLayoutThenSaves(f, "List 0 (item 0), run 0");
    }

    [Fact]
    public void ARunCell_IsRefusedBeforeLayout()
    {
        var f = Setup();
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow().AddCell(new Cell([new TextRun("a⚹", f.Chain())]));
        f.Doc.Add(table);
        RefusedBeforeLayoutThenSaves(f, "Table 0 (row 0, cell 0), run 0");
    }

    [Fact]
    public void ARunCellsOwnForeignChain_IsRefusedBeforeLayout_AsAnUnusedDefaultCellStyleIs()
    {
        var f = Setup(PdfConformance.None);
        using var other = NewDocument(PdfConformance.None);
        var foreign = other.UseTrueTypeFont(DejaVuBytes);
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow().AddCell(new Cell([new TextRun("abc", TextStyle.Default)])
        {
            Style = new TextStyle { FontRef = f.Sans, FallbackFonts = [foreign] },
        });
        f.Doc.Add(table);

        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
    }

    // ── what the walk reads, counted ────────────────────────────────────────────────────────

    // The walk of the elements, then the levels below the second.
    private static int WalkLookups(PdfDocument pdf, PdfConformance claim, IRenderer renderer, bool deepDrawn = false)
    {
        var before = FontPieces.Lookups;
        NavigationPlan.Build([renderer], claim, null, null, deepDrawn, pdf).ReadDrawnLevels();
        return FontPieces.Lookups - before;
    }

    private static TextStyle OwnChain(PdfDocument pdf) => new()
    {
        FontRef = pdf.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf")),
        FallbackFonts = [pdf.UseTrueTypeFont(DejaVuBytes)],
    };

    [Fact]
    public void AListMarker_IsCheckedWithTheItemText()
    {
        var pdf = new PdfDocument();
        var chain = OwnChain(pdf);

        // One lookup per character. The text "ab" with the marker "1." is four; the bullet of an
        // unordered list makes it three; with no claim the walk reads none.
        Assert.Equal(4, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(new ListElement(ListStyle.OrderedDecimal).Add("ab", chain))));
        Assert.Equal(3, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(new ListElement(ListStyle.Unordered).Add("ab", chain))));
        Assert.Equal(0, WalkLookups(pdf, PdfConformance.None, new ListRenderer(new ListElement(ListStyle.Unordered).Add("ab", chain))));
    }

    [Fact]
    public void ANoteBlockAndAHeading_AreCheckedCharacterByCharacter()
    {
        var pdf = new PdfDocument();
        var chain = OwnChain(pdf);

        Assert.Equal(3, WalkLookups(pdf, PdfConformance.PdfA2u, new HeadingRenderer(new Heading("abc", chain))));
        Assert.Equal(2, WalkLookups(pdf, PdfConformance.PdfA2u, new NoteBlockRenderer(new NoteBlock().Add("ab", chain))));
    }

    // ── zoned bands ─────────────────────────────────────────────────────────────────────────

    private static RunningBand Zoned(TextStyle style) =>
        new(new BandZone("left", style), BandZone.Empty, BandZone.Empty);

    [Fact]
    public void AForeignHandleInAZoneRun_IsRefusedBeforeLayout_AndTheDocumentSavesOnceItIsRemoved()
    {
        var f = Setup(PdfConformance.None);
        using var other = NewDocument(PdfConformance.None);
        var foreign = other.UseTrueTypeFont(DejaVuBytes);
        f.Doc.Add(new Paragraph("body"));
        f.Doc.Header = Zoned(new TextStyle { FontRef = f.Sans, FallbackFonts = [foreign] });

        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
        Assert.Contains("The header band, zone 0, run 0", e.Message, StringComparison.Ordinal);
        var again = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", again.ParamName);

        f.Doc.Header = Zoned(f.Chain());
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    // One zone holds three runs, the one at `run` in a style with a handle another document made;
    // the other zones hold a plain run. Every zone and every run of it is read, not the first.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    [InlineData(2, 2)]
    public void AForeignHandleInAnyRunOfAnyZone_IsRefusedBeforeLayout(int zone, int run)
    {
        var f = Setup(PdfConformance.None);
        using var other = NewDocument(PdfConformance.None);
        var foreign = new TextStyle { FontRef = f.Sans, FallbackFonts = [other.UseTrueTypeFont(DejaVuBytes)] };
        var plain = new TextStyle { FontRef = f.Sans };
        BandZone Zone(int z) => new(Enumerable.Range(0, 3).Select(r => new TextRun("x", z == zone && r == run ? foreign : plain)));
        f.Doc.Add(new Paragraph("body"));
        f.Doc.Footer = new RunningBand(Zone(0), Zone(1), Zone(2));

        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
        Assert.Contains($"The footer band, zone {zone}, run {run}", e.Message, StringComparison.Ordinal);
    }

    // The bands of a page-label range are read before the layout as the document's own bands are:
    // a handle another document made is refused retryably, naming the range, and the same save
    // is refused again, which the layout having started would not allow.
    [Theory]
    [InlineData(RunningBandKind.Header, false)]
    [InlineData(RunningBandKind.Footer, false)]
    [InlineData(RunningBandKind.Header, true)]
    [InlineData(RunningBandKind.Footer, true)]
    public void AForeignHandleInARangeBand_IsRefusedBeforeLayout(
        RunningBandKind kind, bool zoned)
    {
        var f = Setup(PdfConformance.None);
        using var other = NewDocument(PdfConformance.None);
        var foreign = new TextStyle { FontRef = f.Sans, FallbackFonts = [other.UseTrueTypeFont(DejaVuBytes)] };
        RunningBand Band(TextStyle style) => zoned ? Zoned(style) : new RunningBand("range", style);
        void Build(TextStyle style)
        {
            var range = kind == RunningBandKind.Header
                ? new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band(style) }
                : new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band(style) };
            f.Doc.Add(new Paragraph("body"));
            f.Doc.Add(new PageBreak { PageLabel = range });
            f.Doc.Add(new Paragraph("more"));
        }

        Build(foreign);
        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
        var named = kind == RunningBandKind.Header ? "The header of " : "The footer of ";
        Assert.Contains(named, e.Message, StringComparison.Ordinal);
        if (zoned) Assert.Contains(", zone 0, run 0", e.Message, StringComparison.Ordinal);
        var again = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", again.ParamName);

        // The same fonts with a chain this document owns save in a document that holds that band.
        var g = Setup(PdfConformance.None);
        var good = new Fonts(g.Doc, g.Sans, g.Dejavu).Chain();
        var range2 = kind == RunningBandKind.Header
            ? new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = Band(good) }
            : new PageLabelRange(PdfPageLabelStyle.Decimal) { Footer = Band(good) };
        g.Doc.Add(new Paragraph("body"));
        g.Doc.Add(new PageBreak { PageLabel = range2 });
        g.Doc.Add(new Paragraph("more"));
        Assert.NotEmpty(ShowLines(Save(g.Doc)));
    }

    [Theory]
    [InlineData((int)Standard14.Symbol, PdfConformance.None)]
    [InlineData((int)Standard14.ZapfDingbats, PdfConformance.None)]
    [InlineData((int)Standard14.Helvetica, PdfConformance.PdfA2u)]
    public void AZoneRunWithAFontNoChainCanExtend_IsRefusedBeforeLayout(int font, PdfConformance claim)
    {
        var f = Setup(claim);
        f.Doc.Add(new Paragraph("body"));
        f.Doc.Footer = Zoned(new TextStyle { Font = (Standard14)font, FallbackFonts = [f.Dejavu] });

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("The footer band, zone 0, run 0", e.Message, StringComparison.Ordinal);
        var again = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Equal(e.Message, again.Message);
    }

    // ── nested list levels (#758) ───────────────────────────────────────────────────────────

    private static ListElement Levels(string text, TextStyle style, ListStyle kind = ListStyle.Unordered)
    {
        var deep = new ListItem(text, style);
        var second = new ListItem(text, style);
        second.AddChild(deep);
        var first = new ListItem(text, style);
        first.AddChild(second);
        return new ListElement(kind).Add(first);
    }

    [Fact]
    public void AnItemBelowTheSecondLevel_IsCheckedOnlyWithDrawNestedListLevelsOn()
    {
        var off = Setup();
        var deep = new ListItem("⚹", off.Chain());
        var second = new ListItem("b", off.Chain());
        second.AddChild(deep);
        var first = new ListItem("a", off.Chain());
        first.AddChild(second);
        off.Doc.Add(new ListElement().Add(first));
        Assert.NotEmpty(ShowLines(Save(off.Doc)));

        var on = Setup();
        on.Doc.DrawNestedListLevels = true;
        var deepOn = new ListItem("⚹", on.Chain());
        var secondOn = new ListItem("b", on.Chain());
        secondOn.AddChild(deepOn);
        var firstOn = new ListItem("a", on.Chain());
        firstOn.AddChild(secondOn);
        on.Doc.Add(new ListElement().Add(firstOn));
        RefusedBeforeLayoutThenSaves(on, "below the second level");
    }

    [Fact]
    public void AnItemBelowTheSecondLevelBuiltFromRuns_IsCheckedOnlyWithDrawNestedListLevelsOn()
    {
        static void Build(Fonts f)
        {
            // The items have no style of their own; only the run of the deepest does.
            var deep = new ListItem([new TextRun("a⚹", f.Chain())]);
            var second = new ListItem("b");
            second.AddChild(deep);
            var first = new ListItem("a");
            first.AddChild(second);
            f.Doc.Add(new ListElement().Add(first));
        }

        var off = Setup();
        Build(off);
        Assert.NotEmpty(ShowLines(Save(off.Doc)));

        var on = Setup();
        on.Doc.DrawNestedListLevels = true;
        Build(on);
        RefusedBeforeLayoutThenSaves(on, "List 0 (item 0, child 0, below the second level), run 0");
    }

    // The most items a list draws below its second level is counted for each list, as the layout
    // counts it, so a list the walk would stop reading in another list's company is read whole.
    [Theory]
    [InlineData(99_999)]
    [InlineData(100_000)]
    public void TheDeepItemCap_IsCountedForEachList(int firstListItems)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;

        var second = new ListItem("b");
        for (var i = 0; i < firstListItems; i++) second.AddChild(new ListItem("c"));
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));

        var deep = new ListItem("a⚹", f.Chain());
        var second2 = new ListItem("b");
        second2.AddChild(deep);
        var first2 = new ListItem("a");
        first2.AddChild(second2);
        f.Doc.Add(new ListElement().Add(first2));

        RefusedBeforeLayoutThenSaves(f, "List 1 (item 0, child 0, below the second level)");
    }

    // With the setting on, the items below the second level are read before the layout whether or
    // not the list is later drawn as its twin (TextStyle.FallbackFonts states which items), so a
    // chain problem there is refused before the layout, retryably, in a document the layout then
    // lays out with two levels. The caller's renderer is found wherever it sits.
    private sealed class CallersRenderer(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnItemBelowTheSecondLevel_IsCheckedWhenACallersRendererMakesEveryListATwin(bool rendererFirst)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var deep = new ListItem("a⚹", f.Chain());
        var second = new ListItem("b");
        second.AddChild(deep);
        var first = new ListItem("a");
        first.AddChild(second);

        if (rendererFirst) f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));
        f.Doc.Add(new ListElement().Add(first));
        if (!rendererFirst) f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));

        // Refused before the layout and saved once the claim is lifted, in a document that is then
        // laid out as its twin.
        RefusedBeforeLayoutThenSaves(f, "below the second level");
        Assert.Contains(f.Doc.Diagnostics, d => d.Message.Contains("renderer of yours", StringComparison.Ordinal));
    }

    // One entry the twin never draws is undrawable for a reason that is not its chain, and a chained
    // item at the third level holds a character no font covers. The list is a twin whatever the
    // chain says, and the chain is still refused before the layout; with the character covered the
    // document saves and draws two levels.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AChainBelowTheSecondLevel_IsRefusedWhileAnotherEntryMakesEveryListATwin(bool undefinedStandard14)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        // A handle's resource name is what the saving document looks up, and it holds TT1 and TT2
        // only, so the third font of another document is one it cannot draw.
        var other = new Document();
        other.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        other.UseTrueTypeFont(DejaVuBytes);
        var foreign = other.UseTrueTypeFont(Bytes("LiberationSerif-Regular.ttf"));
        var undrawable = undefinedStandard14
            ? new TextStyle { Font = (Standard14)99 }
            : new TextStyle { FontRef = foreign };

        ListElement Three(string deepText, TextStyle style)
        {
            var deep = new ListItem(deepText, style);
            var second = new ListItem("b");
            second.AddChild(deep);
            var first = new ListItem("a");
            first.AddChild(second);
            return new ListElement().Add(first);
        }

        f.Doc.Add(Three("fff", undrawable));
        f.Doc.Add(Three("deep⚹", f.Chain()));
        RefusedBeforeLayoutThenSaves(f, "List 1 (item 0, child 0, below the second level)");
        Assert.Contains(f.Doc.Diagnostics, d => d.Message.Contains("a list entry is in a font", StringComparison.Ordinal));
    }

    // A list that becomes its twin while it is laid out (an entry of it fits no page) was read at
    // every level before.
    [Fact]
    public void AChainBelowTheSecondLevel_IsRefusedInAListThatBecomesItsTwinDuringTheLayout()
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var big = new ListItem("big", new TextStyle { FontRef = f.Sans, FontSize = 900 });
        var deep = new ListItem("deep⚹", f.Chain());
        var second = new ListItem("b");
        second.AddChild(big);
        second.AddChild(deep);
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));

        RefusedBeforeLayoutThenSaves(f, "below the second level");
        Assert.Contains(f.Doc.Diagnostics, d => d.Message.Contains("fits no page", StringComparison.Ordinal));
    }

    // The walk reads the children of an item with a null text: a twin refuses the null text nowhere,
    // so a character below it would otherwise save.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheChildrenOfAnItemWithANullText_AreReadForTheChain(bool callersRenderer)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var nullText = new ListItem(null!);
        nullText.AddChild(new ListItem("deep⚹", f.Chain()));
        var second = new ListItem("b");
        second.AddChild(nullText);
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));
        if (callersRenderer) f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        Assert.Contains("List 0 (item 0, child 0, below the second level)", e.Message, StringComparison.Ordinal);

        // Refused before the layout: the second save is refused the same way, not "saved again".
        var again = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Equal(e.Message, again.Message);
    }

    // A twin draws two levels and refuses neither a level past MaxNestingDepth nor an item past the
    // cap, so the walk's limits are the limits of what a chain problem is refused for
    // (TextStyle.FallbackFonts, remarks): the last level and the last item it reads are refused,
    // the next ones are not.
    private static Fonts TwinWithAChainAtLevel(int level)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var first = new ListItem("a");
        var parent = first;
        for (var l = 2; l <= level; l++)
        {
            var item = l == level ? new ListItem("deep⚹", f.Chain()) : new ListItem("b");
            parent.AddChild(item);
            parent = item;
        }

        f.Doc.Add(new ListElement().Add(first));
        f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));
        return f;
    }

    [Fact]
    public void AChainAtLevel100_IsRefusedInATwin()
    {
        var f = TwinWithAChainAtLevel(ListItem.MaxNestingDepth);
        RefusedBeforeLayoutThenSaves(f, "below the second level");
    }

    [Fact]
    public void AChainAtLevel101_IsNotReadInATwin()
    {
        var f = TwinWithAChainAtLevel(ListItem.MaxNestingDepth + 1);
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
        Assert.Contains(f.Doc.Diagnostics, d => d.Message.Contains("renderer of yours", StringComparison.Ordinal));
    }

    private static Fonts TwinWithAChainAfterItems(int itemsBefore)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var second = new ListItem("b");
        for (var i = 0; i < itemsBefore; i++) second.AddChild(new ListItem("c"));
        second.AddChild(new ListItem("deep⚹", f.Chain()));
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));
        f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));
        return f;
    }

    [Fact]
    public void AChainInTheLastItemTheWalkReads_IsRefusedInATwin()
    {
        var f = TwinWithAChainAfterItems(ListItemWalk.MaxItemsBelowSecondLevel - 1);
        RefusedBeforeLayoutThenSaves(f, "below the second level");
    }

    [Fact]
    public void AChainInTheItemAfterTheLastTheWalkReads_IsNotReadInATwin()
    {
        var f = TwinWithAChainAfterItems(ListItemWalk.MaxItemsBelowSecondLevel);
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
        Assert.Contains(f.Doc.Diagnostics, d => d.Message.Contains("renderer of yours", StringComparison.Ordinal));
    }

    // The cap is counted over the whole list in reading order, not for each second-level item:
    // 60,000 items under the first, then the item at the given position under the second. The
    // 100,000th is read and the 100,001st is not.
    [Theory]
    [InlineData(40_000, true)]
    [InlineData(40_001, false)]
    public void TheDeepItemCap_IsCountedOverTheSecondLevelItemsOfOneList(int position, bool read)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var first = new ListItem("a");
        var under1 = new ListItem("b");
        for (var i = 0; i < 60_000; i++) under1.AddChild(new ListItem("c"));
        var under2 = new ListItem("b");
        for (var i = 1; i < position; i++) under2.AddChild(new ListItem("c"));
        under2.AddChild(new ListItem("deep⚹", f.Chain()));
        first.AddChild(under1).AddChild(under2);
        f.Doc.Add(new ListElement().Add(first));
        f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));

        if (read) RefusedBeforeLayoutThenSaves(f, "List 0 (item 0, child 1, below the second level)");
        else Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    // The cap counts paths: one item that its parent holds 100,000 times is 100,000 items, so the
    // item after them is the 100,001st although only two distinct items were built.
    [Theory]
    [InlineData(ListItemWalk.MaxItemsBelowSecondLevel - 1, true)]
    [InlineData(ListItemWalk.MaxItemsBelowSecondLevel, false)]
    public void TheDeepItemCap_CountsAnItemOnceForEachPathToIt(int paths, bool read)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var shared = new ListItem("c");
        var second = new ListItem("b");
        for (var i = 0; i < paths; i++) second.AddChild(shared);
        second.AddChild(new ListItem("deep⚹", f.Chain()));
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));
        f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));

        if (read) RefusedBeforeLayoutThenSaves(f, "List 0 (item 0, child 0, below the second level)");
        else Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    // The levels 1 and 2 are read whatever the setting.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnItemAtTheSecondLevel_IsReadWhateverTheSetting(bool everyLevel)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = everyLevel;
        var second = new ListItem("deep⚹", f.Chain());
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));

        RefusedBeforeLayoutThenSaves(f, "List 0 (item 0, child 0)");
    }

    // A ListRenderer the document holds directly is a list the document holds, read as a
    // ListElement is.
    [Fact]
    public void AListRendererAddedDirectly_IsReadBelowTheSecondLevel()
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var second = new ListItem("b");
        second.AddChild(new ListItem("deep⚹", f.Chain()));
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListRenderer(new ListElement().Add(first)));

        RefusedBeforeLayoutThenSaves(f, "List 0 (item 0, child 0, below the second level)");
    }

    // A list inside a renderer of yours is not read before the layout at any level. It is checked
    // where it is drawn, which is its first two levels, so a character no font covers at the third
    // level is saved, and at the second level is refused after the layout started.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListInsideARendererOfYours_IsCheckedOnlyWhereItIsDrawn(bool everyLevel)
    {
        static ListElement Build(Fonts f, int level)
        {
            var third = new ListItem(level == 3 ? "deep⚹" : "deep", f.Chain());
            var second = new ListItem(level == 2 ? "deep⚹" : "b", f.Chain());
            second.AddChild(third);
            var first = new ListItem("a", f.Chain());
            first.AddChild(second);
            return new ListElement().Add(first);
        }

        var deep = Setup();
        deep.Doc.DrawNestedListLevels = everyLevel;
        deep.Doc.Add(new CallersRenderer(new ListRenderer(Build(deep, 3))));
        Assert.NotEmpty(ShowLines(Save(deep.Doc)));

        var shallow = Setup();
        shallow.Doc.DrawNestedListLevels = everyLevel;
        shallow.Doc.Add(new CallersRenderer(new ListRenderer(Build(shallow, 2))));
        var e = Assert.Throws<InvalidOperationException>(() => Save(shallow.Doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        var again = Assert.Throws<InvalidOperationException>(() => Save(shallow.Doc));
        Assert.Contains("cannot be saved again", again.Message, StringComparison.Ordinal);
    }

    // An item with a null text has no text to read, and its marker is not read either: the walk
    // looks only at the items it can read a text from, and goes on to their children.
    [Fact]
    public void ANullTextItemBelowTheSecondLevel_ReadsNoMarker()
    {
        var pdf = new PdfDocument();
        var chain = OwnChain(pdf);

        static ListElement Build(string? text, TextStyle chain)
        {
            var second = new ListItem("b");
            second.AddChild(new ListItem(text!, chain));
            var first = new ListItem("a");
            first.AddChild(second);
            return new ListElement().Add(first);
        }

        // The text "ab" and the marker U+25AA of level 3 are three lookups; a null text reads none.
        Assert.Equal(3, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(Build("ab", chain)), deepDrawn: true));
        Assert.Equal(0, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(Build(null, chain)), deepDrawn: true));
    }

    // A third-level item that sets no style inherits the chain of its second-level parent, and is
    // read in it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnItemBelowTheSecondLevel_IsReadInTheStyleItInherits(bool callersRenderer)
    {
        var f = Setup();
        f.Doc.DrawNestedListLevels = true;
        var second = new ListItem("b", f.Chain());
        second.AddChild(new ListItem("deep⚹"));
        var first = new ListItem("a");
        first.AddChild(second);
        f.Doc.Add(new ListElement().Add(first));
        if (callersRenderer) f.Doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x"))));

        RefusedBeforeLayoutThenSaves(f, "List 0 (item 0, child 0, below the second level)");
    }

    // T > S > A > S: S sits on its own path, so the walk does not read it again at level 4. A list
    // drawn with every level refuses it, as the layout does, and a twin never draws it there.
    // The control hangs a new item with the same text under A, which the walk reads and refuses.
    private static Document ListWithALoop(bool loop, bool twin)
    {
        var doc = NewDocument(PdfConformance.PdfA2u);
        doc.DrawNestedListLevels = true;
        var dejavu = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes) };
        var chain = new TextStyle
        {
            FontRef = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf")),
            FallbackFonts = [doc.UseTrueTypeFont(Bytes("LiberationSerif-Regular.ttf"))],
        };
        var top = new ListItem("a", dejavu);
        var s = new ListItem("b☀");
        var a = new ListItem("c", chain);
        s.AddChild(a);
        a.AddChild(loop ? s : new ListItem("b☀"));
        top.AddChild(s);
        doc.Add(new ListElement { DefaultStyle = dejavu }.Add(top));
        if (twin) doc.Add(new CallersRenderer(new ParagraphRenderer(new Paragraph("x", dejavu))));
        return doc;
    }

    [Fact]
    public void AnItemThatIsItsOwnAncestor_IsNotReadAgainOnThatPath_InATwin()
    {
        var control = ListWithALoop(loop: false, twin: true);
        var refused = Assert.Throws<InvalidOperationException>(() => Save(control));
        Assert.Contains("U+2600", refused.Message, StringComparison.Ordinal);
        Assert.Contains("below the second level", refused.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => Save(control));

        Assert.NotEmpty(ShowLines(Save(ListWithALoop(loop: true, twin: true))));
    }

    // The walk of one second-level item stops at an item already on its path from that item, and
    // the top-level item is not on that path: it is read once more at level 3, and its child, the
    // second-level item, is the repeat that ends the walk. Each lookup is one character.
    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, 8)]
    [InlineData(2, 7)]
    [InlineData(3, 9)]
    public void TheWalkOfALoop_StopsAtAnItemOnItsOwnPath_NotAtTheTopLevelItem(int shape, int lookups)
    {
        var pdf = new PdfDocument();
        var chain = OwnChain(pdf);
        var top = new ListItem("ab", chain);
        var second = new ListItem("c");
        top.AddChild(second);
        switch (shape)
        {
            case 0: second.AddChild(top); break;
            case 1: second.AddChild(new ListItem("ab")); break;
            case 2: { var third = new ListItem("d"); second.AddChild(third); third.AddChild(second); break; }
            default: { var third = new ListItem("d"); second.AddChild(third); third.AddChild(new ListItem("c")); break; }
        }

        Assert.Equal(lookups, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(new ListElement(ListStyle.Unordered).Add(top)), deepDrawn: true));
    }

    [Fact]
    public void AnItemThatIsItsOwnAncestor_IsRefusedByAListDrawnWithEveryLevel()
    {
        var e = Assert.Throws<InvalidOperationException>(() => Save(ListWithALoop(loop: true, twin: false)));
        Assert.Contains("is its own ancestor", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeepItemsText_AndMarker_AreCheckedAtEveryLevelTheDocumentDraws()
    {
        var pdf = new PdfDocument();
        var chain = OwnChain(pdf);

        // Three levels of the text "ab" and a one-character bullet each: 3 lookups a level.
        var list = Levels("ab", chain);
        Assert.Equal(9, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(list), deepDrawn: true));
        Assert.Equal(6, WalkLookups(pdf, PdfConformance.PdfA2u, new ListRenderer(list), deepDrawn: false));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void ADeepEntryIsUndrawable_OnlyWhenEveryLevelIsDrawn(bool everyLevel, bool undrawable)
    {
        var pdf = new PdfDocument { Conformance = PdfConformance.PdfA2u };
        var chain = new TextStyle
        {
            FontRef = pdf.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf")),
            FallbackFonts = [pdf.UseTrueTypeFont(DejaVuBytes)],
        };
        var deep = new ListItem("⚹", chain);
        var second = new ListItem("b", chain);
        second.AddChild(deep);
        var first = new ListItem("a", chain);
        first.AddChild(second);

        var run = ListLayoutRun.Begin(pdf, out var previous);
        try
        {
            Assert.Equal(undrawable, ListRenderer.HoldsUndrawableEntry(new ListElement().Add(first), run, everyLevel));
        }
        finally
        {
            ListLayoutRun.End(previous);
        }
    }
}
