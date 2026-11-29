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

    private static int WalkLookups(PdfDocument pdf, PdfConformance claim, IRenderer renderer, bool deepDrawn = false)
    {
        var before = FontPieces.Lookups;
        NavigationPlan.Build([renderer], claim, null, null, deepDrawn, pdf);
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
    public void AnItemBelowTheSecondLevel_IsCheckedOnlyWhenTheDocumentDrawsIt()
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
