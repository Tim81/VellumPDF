// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Elements.Table;
using VellumPdf.Layout.Rendering;
using VellumPdf.TestSupport;
using Xunit;
using static VellumPdf.Layout.Tests.FontReportSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A style's <see cref="TextStyle.FallbackFonts"/> (#601). Glyph ids and widths in the expected
/// values come from the fonts' own cmap and hmtx tables read with fontTools, not from this
/// library: LiberationSans a = gid 68 (0x44), b = 69, space = 3, 556/556/278 wide; DejaVuSans
/// U+2609 = 3809 (0x0EE1), U+263D = 3861 (0x0F15), 896 wide; neither Liberation face holds
/// U+2609, U+263D or U+3000, DejaVuSans holds neither U+3000 nor U+26B9.
/// </summary>
public sealed class FontFallbackTests
{
    private static byte[] Bytes(string file) => File.ReadAllBytes(Path.Combine(FontsDir, file));

    private static string Content(byte[] pdf) => PdfTestUtil.DecompressAllFlatStreams(pdf);

    private static List<string> Operators(byte[] pdf, params string[] endings) =>
        [.. Content(pdf).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => endings.Any(e => l.EndsWith(e, StringComparison.Ordinal)))];

    private sealed record Fonts(Document Doc, EmbeddedFontHandle Sans, EmbeddedFontHandle Dejavu);

    private static Fonts Setup(PdfConformance claim = PdfConformance.None)
    {
        var doc = NewDocument(claim);
        // LiberationSans first, so it is TT1 and DejaVuSans TT2.
        var sans = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        var dejavu = doc.UseTrueTypeFont(DejaVuBytes);
        return new Fonts(doc, sans, dejavu);
    }

    private static TextStyle Chain(EmbeddedFontHandle primary, params EmbeddedFontHandle[] chain) =>
        new() { FontRef = primary, FallbackFonts = chain };

    // ── the known answer ────────────────────────────────────────────────────────────────────

    [Fact]
    public void EachPieceIsShownInItsOwnFont_WithoutRepositioningBetweenPieces()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("a☉b ☽", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        Assert.Equal(["/TT1 12 Tf", "/TT2 12 Tf", "/TT1 12 Tf", "/TT2 12 Tf"], TfLines(pdf));
        Assert.Equal(["<0044> Tj", "<0EE1> Tj", "<00450003> Tj", "<0F15> Tj"], ShowLines(pdf));
        Assert.Single(Operators(pdf, " Tm"));
        Assert.Equal(
            ["3 beginbfchar", "<0003> <0020>", "<0044> <0061>", "<0045> <0062>",
             "2 beginbfchar", "<0EE1> <2609>", "<0F15> <263D>"],
            BfcharLines(pdf));
        Assert.Empty(f.Doc.Diagnostics);
    }

    [Fact]
    public void WidthsOfBothFontsComeFromTheirOwnPrograms()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("a☉b ☽", Chain(f.Sans, f.Dejavu)));
        var file = System.Text.Encoding.Latin1.GetString(Save(f.Doc));

        // /W of LiberationSans: glyph 0 = 750, space = 278, a and b = 556; of DejaVuSans: glyph 0
        // = 600 and the two symbols 896.
        Assert.Contains("/W [0 [750] 3 [278] 68 [556 556]]", file, StringComparison.Ordinal);
        Assert.Contains("/W [0 [600] 3809 [896] 3861 [896]]", file, StringComparison.Ordinal);
    }

    [Fact]
    public void TextThatStartsInTheFallbackSelectsItFirst()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("☉a", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        Assert.Equal(["/TT2 12 Tf", "/TT1 12 Tf"], TfLines(pdf));
        Assert.Equal(["<0EE1> Tj", "<0044> Tj"], ShowLines(pdf));
    }

    [Fact]
    public void MeasureString_SumsThePieces_EachInItsOwnFont()
    {
        var f = Setup();
        var style = Chain(f.Sans, f.Dejavu);
        Assert.Equal(24.096, style.MeasureString("a☉b"), 9);
        Assert.Equal(22.344, f.Sans.MeasureString("a☉b", 12), 9);
        Assert.Equal(f.Sans.MeasureString("ab", 12), style.MeasureString("ab"), 12);
    }

    [Fact]
    public void RightAlignedLine_UsesTheChainedWidth()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("a☉b", Chain(f.Sans, f.Dejavu)) { Alignment = HorizontalAlignment.Right });
        var tm = Operators(Save(f.Doc), " Tm").Single();

        // A4 is 595.28 wide, the margins are 72, and the line is 24.096 wide.
        var x = double.Parse(tm.Split(' ')[4], CultureInfo.InvariantCulture);
        Assert.Equal(595.28 - 72 - 24.096, x, 3);
    }

    [Fact]
    public void FontStateCarriesAcrossRunsOfDifferentStyleInstances()
    {
        var f = Setup();
        var p = new Paragraph("x ☉", Chain(f.Sans, f.Dejavu));
        p.Add("b", Chain(f.Sans, f.Dejavu));
        f.Doc.Add(p);
        var pdf = Save(f.Doc);

        // The first run ends in TT2, so the second run's b needs TT1 again.
        Assert.Equal(["/TT1 12 Tf", "/TT2 12 Tf", "/TT1 12 Tf"], TfLines(pdf));
        Assert.Contains("<0045> Tj", ShowLines(pdf));
    }

    [Fact]
    public void StandardFourteenPrimary_DrawsWinAnsiItself_AndTheRestFromTheFallback()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("a☉b ☽", new TextStyle { Font = Standard14.Helvetica, FallbackFonts = [f.Dejavu] }));
        var pdf = Save(f.Doc);

        Assert.Equal(["/F1 12 Tf", "/TT2 12 Tf", "/F1 12 Tf", "/TT2 12 Tf"], TfLines(pdf));
        Assert.Equal(["(a) Tj", "<0EE1> Tj", "(b ) Tj", "<0F15> Tj"], ShowLines(pdf));
    }

    [Fact]
    public void ANonBmpScalar_IsLookedUpAsOneScalar()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("a\U0001F600", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        Assert.Equal(["<0044> Tj", "<16E1> Tj"], ShowLines(pdf));
        Assert.Contains("<16E1> <D83DDE00>", BfcharLines(pdf));
    }

    // ── U+202F: a font that holds it draws it, a stand-in does not count as coverage ─────────

    [Fact]
    public void ANarrowNoBreakSpace_IsDrawnByTheFallbackThatHoldsIt_NotByThePrimarysStandIn()
    {
        using var doc = NewDocument(PdfConformance.None);
        var mono = doc.UseTrueTypeFont(Bytes("LiberationMono-Regular.ttf"));
        var dejavu = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Paragraph("1 000", Chain(mono, dejavu)));
        var pdf = Save(doc);

        Assert.Equal(["<0014> Tj", "<0B12> Tj", "<001300130013> Tj"], ShowLines(pdf));
    }

    [Fact]
    public void ANarrowNoBreakSpace_TakesTheFirstFontOfTheChainThatHoldsIt()
    {
        using var doc = NewDocument(PdfConformance.None);
        var mono = doc.UseTrueTypeFont(Bytes("LiberationMono-Regular.ttf"));
        var sans = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf"));
        var dejavu = doc.UseTrueTypeFont(DejaVuBytes);
        doc.Add(new Paragraph("1 000", Chain(mono, sans, dejavu)));

        Assert.Contains("<07F5> Tj", ShowLines(Save(doc)));
    }

    [Fact]
    public void AStandIn_IsDrawnNotRefused_UnderAClaim()
    {
        using var doc = NewDocument(PdfConformance.PdfA2u);
        var mono = doc.UseTrueTypeFont(Bytes("LiberationMono-Regular.ttf"));
        var bold = doc.UseTrueTypeFont(Bytes("LiberationMono-Bold.ttf"));
        doc.Add(new Paragraph("1 000", Chain(mono, bold)));
        var pdf = Save(doc);

        Assert.Equal(["<00140062001300130013> Tj"], ShowLines(pdf));
    }

    [Fact]
    public void TheFirstFontThatCovers_WinsOverALaterOne()
    {
        var f = Setup();
        var other = f.Doc.UseTrueTypeFont(Bytes("LiberationSerif-Regular.ttf"));
        f.Doc.Add(new Paragraph("☉", Chain(other, f.Dejavu, f.Sans)));
        var first = Save(f.Doc);

        var g = Setup();
        var otherToo = g.Doc.UseTrueTypeFont(Bytes("LiberationSerif-Regular.ttf"));
        g.Doc.Add(new Paragraph("☉", Chain(otherToo, g.Sans, g.Dejavu)));
        Assert.Equal(ShowLines(first), ShowLines(Save(g.Doc)));
    }

    // ── a character no font covers ───────────────────────────────────────────────────────────

    [Fact]
    public void AnUncoveredCharacter_WithoutAClaim_IsReportedWithTheFontsTried()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("a⚹", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NotdefGlyph, item.Code);
        Assert.Equal(
            "U+26B9 has no glyph in LiberationSans (TT1) or in its fallback fonts DejaVuSans (TT2) and is drawn as glyph 0 (.notdef).",
            item.Message);
        Assert.Null(item.Clause);
        Assert.Equal(1, item.Count);
        Assert.Equal(["/TT1 12 Tf"], TfLines(pdf));
        Assert.Equal(["<00440000> Tj"], ShowLines(pdf));
    }

    // The message of the one item per character and primary font is built at the first
    // synchronisation after the character is drawn: after each part of an element on one page,
    // each list item and each band (LayoutDiagnosticCode.NotdefGlyph, remarks).
    [Fact]
    public void TheFontsTriedOfAnUncoveredCharacter_AreThoseOfAChainedStyleOfTheSameElement()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph([new TextRun("⚹", new TextStyle { FontRef = f.Sans }), new TextRun("⚹", Chain(f.Sans, f.Dejavu))]));
        Save(f.Doc);

        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Equal(2, item.Count);
        Assert.Contains("or in its fallback fonts DejaVuSans (TT2)", item.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFontsTriedOfAnUncoveredCharacter_IgnoreAChainMetInALaterElement()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("⚹", new TextStyle { FontRef = f.Sans }));
        f.Doc.Add(new Paragraph("⚹", Chain(f.Sans, f.Dejavu)));
        Save(f.Doc);

        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Equal(2, item.Count);
        Assert.DoesNotContain("fallback fonts", item.Message, StringComparison.Ordinal);
    }

    // The message is built after the part of the element drawn on one page, so a chain met on a
    // later page of the same element does not change it. The filler sets the page count, which the
    // test asserts so that the geometry it relies on cannot drift unnoticed.
    [Theory]
    [InlineData(10, 1, true)]
    [InlineData(1300, 2, false)]
    [InlineData(2000, 3, false)]
    public void TheFontsTriedOfAnUncoveredCharacter_AreThoseOfTheFirstPageThatDrewIt(int words, int pages, bool named)
    {
        var f = Setup();
        var plain = new TextStyle { FontRef = f.Sans };
        var filler = string.Join(' ', Enumerable.Repeat("word", words)) + " ";
        f.Doc.Add(new Paragraph([new TextRun("⚹ ", plain), new TextRun(filler, plain), new TextRun("⚹", Chain(f.Sans, f.Dejavu))]));
        var pdf = Save(f.Doc);

        Assert.Equal(pages, PlacementLoopSupport.PageCount(pdf));
        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Equal(2, item.Count);
        Assert.Equal(named, item.Message.Contains("or in its fallback fonts DejaVuSans (TT2)", StringComparison.Ordinal));
    }

    [Fact]
    public void TheFontsTriedOfAnUncoveredCharacter_AreThoseOfAChainedStyleOnTheSamePageOfALongElement()
    {
        var f = Setup();
        var plain = new TextStyle { FontRef = f.Sans };
        var filler = string.Join(' ', Enumerable.Repeat("word", 2000)) + " ";
        f.Doc.Add(new Paragraph([new TextRun(filler, plain), new TextRun("⚹ ", plain), new TextRun("⚹", Chain(f.Sans, f.Dejavu))]));
        var pdf = Save(f.Doc);

        Assert.Equal(3, PlacementLoopSupport.PageCount(pdf));
        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Contains("or in its fallback fonts DejaVuSans (TT2)", item.Message, StringComparison.Ordinal);
    }

    // A list synchronises the encoding warnings before every marker, so its part ends at each item:
    // an item that draws the character without a chain fixes the message even where a later item
    // on the same page has one, and a chain inside one item's runs is met in the same part.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void TheFontsTriedOfAnUncoveredCharacter_AreThoseOfTheItemThatDrewItFirst_InAList(bool oneItem, bool named)
    {
        var f = Setup();
        var plain = new TextStyle { FontRef = f.Sans };
        var list = new ListElement();
        if (oneItem)
            list.Add(new ListItem([new TextRun("one ⚹", plain), new TextRun(" two ⚹", Chain(f.Sans, f.Dejavu))]));
        else
            list.Add(new ListItem("one ⚹", plain)).Add(new ListItem("two ⚹", Chain(f.Sans, f.Dejavu)));
        f.Doc.Add(list);
        var pdf = Save(f.Doc);

        Assert.Equal(1, PlacementLoopSupport.PageCount(pdf));
        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Equal(2, item.Count);
        Assert.Equal(named, item.Message.Contains("or in its fallback fonts DejaVuSans (TT2)", StringComparison.Ordinal));
    }

    // The bullet is drawn through the list's own synchronisation, once before the marker and once
    // after it. The fonts below map the letters and not U+2022, so the bullet is drawn as glyph 0.
    private static int[] Letters()
    {
        var l = new List<int> { 0x20, '.' };
        for (var c = '0'; c <= '9'; c++) l.Add(c);
        for (var c = 'a'; c <= 'z'; c++) l.Add(c);
        return [.. l];
    }

    // The sync after a marker: item text that draws U+2022 in a style with no chain, then a run of
    // the same item with a chain. The item's report is built after the marker and is the plain one.
    [Fact]
    public void AMarkerSync_AfterTheMarker_EndsTheReportOfTheItemBeforeALaterChain()
    {
        var doc = NewDocument(PdfConformance.None);
        var plain = new TextStyle { FontRef = doc.UseTrueTypeFont(SyntheticOutlineFont("SynA", Letters())) };
        var chained = new TextStyle
        {
            FontRef = plain.FontRef,
            FallbackFonts = [doc.UseTrueTypeFont(SyntheticOutlineFont("SynB", 'x'))],
        };
        doc.Add(new ListElement().Add(new ListItem([new TextRun("a", plain), new TextRun(" b •", chained)]) { Style = plain }));
        Save(doc);

        var item = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NotdefGlyph, item.Code);
        Assert.Equal(
            "U+2022 has no glyph in SynA (TT1) and is drawn as glyph 0 (.notdef).",
            item.Message);
    }

    // The sync before a marker: item 1 draws U+2022 in a plain style, so the report of that
    // character is built before item 2 draws its marker in a chained style. Without the sync before
    // the marker the chain of item 2 would be the one the report names.
    [Fact]
    public void AMarkerSync_BeforeTheMarker_KeepsTheChainOfALaterItemOutOfTheReport()
    {
        var doc = NewDocument(PdfConformance.None);
        var a = doc.UseTrueTypeFont(SyntheticOutlineFont("SynA", Letters()));
        var b = doc.UseTrueTypeFont(SyntheticOutlineFont("SynB", 'x'));
        var withBullet = new TextStyle { FontRef = doc.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf")) };
        doc.Add(new ListElement()
            .Add(new ListItem([new TextRun("a •", new TextStyle { FontRef = a })]) { Style = withBullet })
            .Add(new ListItem("b", new TextStyle { FontRef = a, FallbackFonts = [b] })));
        Save(doc);

        var item = Assert.Single(doc.Diagnostics);
        Assert.Equal(2, item.Count);
        Assert.Equal(
            "U+2022 has no glyph in SynA (TT1) and is drawn as glyph 0 (.notdef).",
            item.Message);
    }

    [Fact]
    public void AnUncoveredCharacter_WithStrictDiagnostics_RefusesTheSave()
    {
        var f = Setup();
        f.Doc.StrictDiagnostics = true;
        f.Doc.Add(new Paragraph("a⚹", Chain(f.Sans, f.Dejavu)));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("NotdefGlyph", e.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2b, "ISO 19005-2:2011, 6.2.11.8")]
    [InlineData(PdfConformance.PdfA2u, "ISO 19005-2:2011, 6.2.11.8")]
    [InlineData(PdfConformance.PdfA2a, "ISO 19005-2:2011, 6.2.11.8")]
    [InlineData(PdfConformance.PdfUA1, "ISO 14289-1:2014, 7.21.8")]
    public void AnUncoveredCharacter_UnderAClaim_IsRefusedBeforeAnyLayout_AndTheDocumentSavesOnceTheClaimIsGone(
        PdfConformance claim, string clause)
    {
        var f = Setup(claim);
        f.Doc.Add(new Paragraph("a⚹", Chain(f.Sans, f.Dejavu)));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        Assert.Contains("Paragraph 0, run 0", e.Message, StringComparison.Ordinal);
        Assert.Contains("LiberationSans (TT1), DejaVuSans (TT2)", e.Message, StringComparison.Ordinal);
        Assert.Contains(clause, e.Message, StringComparison.Ordinal);

        f.Doc.Conformance = PdfConformance.None;
        Assert.Equal(["<00440000> Tj"], ShowLines(Save(f.Doc)));
    }

    [Fact]
    public void ACellWithAnUncoveredSpaceSeparator_IsRefusedBeforeLayout_AndAParagraphDrawsItAsASpace()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow().AddCell(new Cell("ca　cb") { Style = Chain(f.Sans, f.Dejavu) });
        f.Doc.Add(table);
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+3000", e.Message, StringComparison.Ordinal);
        Assert.Contains("Table 0 (row 0, cell 0)", e.Message, StringComparison.Ordinal);

        var g = Setup(PdfConformance.PdfA2u);
        g.Doc.Add(new Paragraph("pa　pb", Chain(g.Sans, g.Dejavu)));
        Assert.Contains("<00530044000300530045> Tj", ShowLines(Save(g.Doc)));
    }

    [Fact]
    public void ARunCellWithAnUncoveredSpaceSeparator_IsRefusedBeforeLayout()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow().AddCell(new Cell([new TextRun("ca\u3000cb", Chain(f.Sans, f.Dejavu))]));
        f.Doc.Add(table);
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+3000", e.Message, StringComparison.Ordinal);
        Assert.Contains("Table 0 (row 0, cell 0)", e.Message, StringComparison.Ordinal);

        // Refused before any layout, so the document saves once the claim is gone.
        f.Doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    // A range's band is named as the range's in a refusal that is raised where the band is drawn;
    // the document's band keeps its name, also when a range holds the same instance.
    [Theory]
    [InlineData(true, false, "The header of the range Document.PageLabel starts holds U+26B9 ")]
    [InlineData(false, false, "The footer of the range Document.PageLabel starts holds U+26B9 ")]
    [InlineData(true, true, "The header of the range PageBreak 1 starts holds U+26B9 ")]
    [InlineData(false, true, "The footer of the range PageBreak 1 starts holds U+26B9 ")]
    public void ARangeBandWithAnUncoveredCharacter_IsRefusedNamingTheRange(bool header, bool zoned, string start)
    {
        var f = Setup(PdfConformance.PdfA2u);
        var style = Chain(f.Sans, f.Dejavu);
        var band = zoned
            ? new RunningBand(new BandZone("a\u26B9", style), BandZone.Empty, BandZone.Empty)
            : new RunningBand("a\u26B9", style);
        var range = new PageLabelRange(PdfPageLabelStyle.Decimal)
        {
            Header = header ? band : null,
            Footer = header ? null : band,
        };
        f.Doc.Add(new Paragraph("body", style));
        if (zoned)
        {
            f.Doc.Add(new PageBreak { PageLabel = range });
            f.Doc.Add(new Paragraph("body", style));
        }
        else
            f.Doc.PageLabel = range;

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.StartsWith(start, e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AfterARangesBand_TextOnTheNextPageIsNotNamedAfterTheRange()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var style = Chain(f.Sans, f.Dejavu);
        f.Doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = new RunningBand("ab", style) };
        f.Doc.Add(new Paragraph("body", style));
        f.Doc.Add(new PageBreak());
        f.Doc.Add(new Forwarding(new Paragraph("a\u26B9", style)));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.StartsWith("Custom ", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDocumentsFooterBesideARangesHeader_IsNamedAsTheDocumentsBand()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var style = Chain(f.Sans, f.Dejavu);
        f.Doc.SetFooter("a\u26B9", style);
        f.Doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = new RunningBand("ab", style) };
        f.Doc.Add(new Paragraph("body", style));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.StartsWith("Footer band holds U+26B9 ", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARendererRunAgainAfterARefusalInARangesBand_NamesItsOwnPlace()
    {
        using var pdf = new PdfDocument { Conformance = PdfConformance.PdfA2u };
        var style = Chain(pdf.UseTrueTypeFont(Bytes("LiberationSans-Regular.ttf")), pdf.UseTrueTypeFont(DejaVuBytes));
        var renderer = new DocumentRenderer(pdf)
        {
            DocumentPageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = new RunningBand("a\u26B9", style) },
        };
        renderer.Add(new ParagraphRenderer(new Paragraph("body", style)));
        var first = Assert.Throws<InvalidOperationException>(() => renderer.Render(new MemoryStream()));
        Assert.StartsWith("The header of the range ", first.Message, StringComparison.Ordinal);

        // Drawn before any band of the second run.
        renderer.Add(new Forwarding(new Paragraph("a\u26B9", style)));
        var second = Assert.Throws<InvalidOperationException>(() => renderer.Render(new MemoryStream()));
        Assert.StartsWith("Custom ", second.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDocumentsBandARangeAlsoHolds_IsNamedAsTheDocumentsBand()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var style = Chain(f.Sans, f.Dejavu);
        var band = new RunningBand("a\u26B9", style);
        f.Doc.Header = band;
        f.Doc.PageLabel = new PageLabelRange(PdfPageLabelStyle.Decimal) { Header = band };
        f.Doc.Add(new Paragraph("body", style));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.StartsWith("Header band holds U+26B9 ", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATabInAParagraph_IsCheckedAsASpace()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("a\tb", Chain(f.Sans, f.Dejavu)));
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    [Fact]
    public void AFooterWithAnUncoveredCharacter_IsRefusedWhereItIsDrawn_AndTheDocumentCannotBeSavedAgain()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("body", Chain(f.Sans, f.Dejavu)));
        f.Doc.SetFooter("a⚹", Chain(f.Sans, f.Dejavu));

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        var again = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("cannot be saved again", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFooterThatCoversEveryCharacter_Draws_InEachFont()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("body", Chain(f.Sans, f.Dejavu)));
        f.Doc.SetFooter("a☉b", Chain(f.Sans, f.Dejavu));
        Assert.Contains("<0EE1> Tj", ShowLines(Save(f.Doc)));
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2u, true)]
    [InlineData(PdfConformance.PdfA2a, true)]
    [InlineData(PdfConformance.PdfA2b, false)]
    public void U_FEFF_InAChainedStyle_IsRefusedWhereTheClauseForbidsItsToUnicodeValue(PdfConformance claim, bool refused)
    {
        var f = Setup(claim);
        f.Doc.Add(new Paragraph("a﻿b", new TextStyle { FontRef = f.Dejavu, FallbackFonts = [f.Sans] }));

        if (!refused)
        {
            Assert.NotEmpty(ShowLines(Save(f.Doc)));
            return;
        }

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("ISO 19005-2:2011, 6.2.11.7.2", e.Message, StringComparison.Ordinal);
        Assert.Contains("U+FEFF", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void U_FFFE_IsReportedAsAToUnicodeValue_NotAsAMissingGlyph()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("￾", Chain(f.Sans, f.Dejavu)));
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("6.2.11.7.2", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void U_0000_IsRefusedAsAToUnicodeValue()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("a\u0000b", Chain(f.Sans, f.Dejavu)));
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("6.2.11.7.2", e.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PdfConformance.PdfA2a, true)]
    [InlineData(PdfConformance.PdfA2u, false)]
    [InlineData(PdfConformance.PdfA2b, false)]
    public void APrivateUseCharacter_IsRefusedUnderPdfA2aOnly(PdfConformance claim, bool refused)
    {
        var f = Setup(claim);
        // DejaVuSans maps U+EF00, so the character has a glyph and only the clause refuses it.
        f.Doc.Add(new Paragraph("ab", Chain(f.Sans, f.Dejavu)));

        if (!refused)
        {
            Assert.NotEmpty(ShowLines(Save(f.Doc)));
            return;
        }

        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("ISO 19005-2:2011, 6.2.11.7.3", e.Message, StringComparison.Ordinal);
        Assert.Contains("U+EF00", e.Message, StringComparison.Ordinal);

        // The remedy names the enumeration value to set, which is what the property takes. The
        // whole text after the site, which differs with the element:
        Assert.EndsWith(
            " holds U+EF00 at index 1 of its text in a style with a fallback chain, and the document claims PDF/A-2a. "
            + "ISO 19005-2:2011, 6.2.11.7.3 requires an ActualText entry for a character in the Private Use Area, "
            + "and this text has none. Put it in a TextRun with ActualText set where the element takes runs (a run "
            + "cell for a string cell, a zone for a running band). A plain string that no runs can replace, such as "
            + "an index term, a bookmark title, a page label prefix or the text of a number label, takes none: leave "
            + "the character out. Or set Document.Conformance to PdfA2u or None.",
            e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APrivateUseCharacterNoFontCovers_IsRefusedAsPrivateUse_BeforeItIsRefusedAsMissing()
    {
        var f = Setup(PdfConformance.PdfA2a);
        f.Doc.Add(new Paragraph("a􏿽b", Chain(f.Sans, f.Dejavu)));
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("6.2.11.7.3", e.Message, StringComparison.Ordinal);
        Assert.Contains("U+10FFFD", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AForeignHandleOnABandStyle_IsRefusedBeforeLayout_AndTheDocumentStaysSaveable()
    {
        var f = Setup();
        using var other = NewDocument(PdfConformance.None);
        var foreign = other.UseTrueTypeFont(DejaVuBytes);
        f.Doc.Add(new Paragraph("body"));
        f.Doc.SetFooter("foot", new TextStyle { FontRef = f.Sans, FallbackFonts = [foreign] });

        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
        Assert.Contains("The footer band", e.Message, StringComparison.Ordinal);

        f.Doc.SetFooter("foot");
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    [Theory]
    [InlineData(0xF0000)]
    [InlineData(0x10FFFD)]
    public void ASupplementaryPrivateUseScalar_IsPrivateUse(int scalar) =>
        Assert.True(FallbackChecks.IsPrivateUse(scalar));

    [Theory]
    [InlineData(0xDFFF)]
    [InlineData(0xF900)]
    [InlineData(0xFFFFE)]
    public void AScalarOutsideThePrivateUseAreas_IsNot(int scalar) =>
        Assert.False(FallbackChecks.IsPrivateUse(scalar));

    // ── the refusals of the chain itself ─────────────────────────────────────────────────────

    [Fact]
    public void TheAccessor_RefusesANullList_ANullEntry_AndMoreThan64Entries()
    {
        var f = Setup();
        var null1 = Assert.Throws<ArgumentNullException>(() => new TextStyle { FallbackFonts = null! });
        Assert.Equal("value", null1.ParamName);
        var null2 = Assert.Throws<ArgumentException>(() => new TextStyle { FallbackFonts = [f.Dejavu, null!] });
        Assert.Equal("value", null2.ParamName);
        Assert.Contains("index 1", null2.Message, StringComparison.Ordinal);

        var sixtyFour = Enumerable.Repeat(f.Dejavu, 64).ToArray();
        Assert.Equal(64, new TextStyle { FallbackFonts = sixtyFour }.FallbackFonts.Count);
        var tooMany = Assert.Throws<ArgumentException>(
            () => new TextStyle { FallbackFonts = Enumerable.Repeat(f.Dejavu, 65).ToArray() });
        Assert.Equal("value", tooMany.ParamName);
    }

    [Fact]
    public void TheAccessor_StoresACopy()
    {
        var f = Setup();
        var list = new List<EmbeddedFontHandle> { f.Dejavu };
        var style = new TextStyle { FallbackFonts = list };
        list.Add(f.Sans);

        Assert.Single(style.FallbackFonts);
        Assert.Empty(new TextStyle().FallbackFonts);
    }

    [Fact]
    public void AHandleFromAnotherDocument_IsRefused_WhetherOrNotACharacterNeedsIt_AndTheDocumentStaysSaveable()
    {
        var f = Setup();
        using var other = NewDocument(PdfConformance.None);
        var foreign = other.UseTrueTypeFont(DejaVuBytes);
        var style = new TextStyle { FontRef = f.Sans, FallbackFonts = [foreign] };
        f.Doc.Add(new Paragraph("abc", style));

        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
        var again = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", again.ParamName);
    }

    [Fact]
    public void AChainOnSymbol_OrZapfDingbats_OrAnUnnamedValue_IsRefused()
    {
        foreach (var font in new[] { Standard14.Symbol, Standard14.ZapfDingbats, (Standard14)99 })
        {
            var f = Setup();
            f.Doc.Add(new Paragraph("abc", new TextStyle { Font = font, FallbackFonts = [f.Dejavu] }));
            var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
            Assert.Contains("fallback chain", e.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AChainOnAStandardFourteenPrimary_IsRefusedUnderAClaim()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("abc", new TextStyle { Font = Standard14.Helvetica, FallbackFonts = [f.Dejavu] }));
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("ISO 19005-2:2011, 6.2.11.4.1", e.Message, StringComparison.Ordinal);
        Assert.Contains("Helvetica", e.Message, StringComparison.Ordinal);

        f.Doc.Conformance = PdfConformance.None;
        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    [Fact]
    public void TheCopyMadeForAPageReference_KeepsTheChain()
    {
        var f = Setup();
        var style = Chain(f.Sans, f.Dejavu);
        var copy = style.WithLinkAnchor("target");

        Assert.Equal(style.FallbackFonts, copy.FallbackFonts);
        Assert.True(copy.HasChain);
    }

    // A renderer of the caller's that forwards to a built-in one: the walk over the added elements
    // cannot see the style inside it, so only the checks made as the text is drawn can refuse it.
    private sealed class Forwarding(Paragraph paragraph) : IRenderer
    {
        private readonly ParagraphRenderer _inner = new(paragraph);

        public LayoutResult Layout(LayoutContext context) => _inner.Layout(context);

        public void Draw(DrawContext context) => _inner.Draw(context);
    }

    [Fact]
    public void AForeignHandleInARendererOfTheCallers_IsRefusedWhereItIsDrawn()
    {
        var f = Setup();
        using var other = NewDocument(PdfConformance.None);
        var foreign = other.UseTrueTypeFont(DejaVuBytes);
        f.Doc.Add(new Forwarding(new Paragraph("abc", new TextStyle { FontRef = f.Sans, FallbackFonts = [foreign] })));

        var e = Assert.Throws<ArgumentException>(() => Save(f.Doc));
        Assert.Equal("FallbackFonts", e.ParamName);
        var again = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("cannot be saved again", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUncoveredCharacterInARendererOfTheCallers_IsRefusedUnderAClaim_AndDrawnWithout()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Forwarding(new Paragraph("a⚹", Chain(f.Sans, f.Dejavu))));
        var e = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("U+26B9", e.Message, StringComparison.Ordinal);
        Assert.Contains("6.2.11.8", e.Message, StringComparison.Ordinal);

        var g = Setup();
        g.Doc.Add(new Forwarding(new Paragraph("a⚹", Chain(g.Sans, g.Dejavu))));
        Assert.Equal(["<00440000> Tj"], ShowLines(Save(g.Doc)));
    }

    [Fact]
    public void APreformattedBlockRefusesAChain()
    {
        var f = Setup();
        var e = Assert.Throws<ArgumentException>(() => new Preformatted("x", Chain(f.Sans, f.Dejavu)));
        Assert.Equal("style", e.ParamName);
    }

    // ── MeasureString keeps its documented exceptions ───────────────────────────────────────

    [Fact]
    public void MeasureString_OnAChainedStyle_ThrowsWhatItThrowsWithoutAChain()
    {
        var f = Setup();
        var embedded = Chain(f.Sans, f.Dejavu);
        Assert.Throws<NullReferenceException>(() => embedded.MeasureString(null!));
        var lone = Assert.Throws<ArgumentException>(() => embedded.MeasureString("a\uD800b"));
        Assert.Equal("s", lone.ParamName);

        var helvetica = new TextStyle { Font = Standard14.Helvetica, FallbackFonts = [f.Dejavu] };
        Assert.Equal(20.016, helvetica.MeasureString("a\uD800b"), 9);
        Assert.Throws<NullReferenceException>(() => helvetica.MeasureString(null!));
    }

    // ── nulls that main saves are still saved when a chained style is present ───────────────

    [Fact]
    public void ANullRunStyle_AndANullCellContent_StillSave_NextToAChainedParagraph()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("chained", Chain(f.Sans, f.Dejavu)));
        f.Doc.Add(new Paragraph([new TextRun("word ", TextStyle.Default), new TextRun("  ", null!)]));
        var table = new TableElement().SetColumnWidths(100);
        table.AddRow().AddCell(new Cell(null!));
        f.Doc.Add(table);

        Save(f.Doc);
        Assert.Contains(f.Doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.NullTextRunStyle);
    }

    [Fact]
    public void AListItemWithANullText_KeepsItsOwnRefusal_NextToAChainedParagraph()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("chained", Chain(f.Sans, f.Dejavu)));
        var list = new ListElement();
        list.Add(new ListItem(null!));
        f.Doc.Add(list);

        var e = Assert.Throws<ArgumentNullException>(() => Save(f.Doc));
        Assert.Equal("text", e.ParamName);
        var again = Assert.Throws<InvalidOperationException>(() => Save(f.Doc));
        Assert.Contains("cannot be saved again", again.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AListItemBelowTheSecondLevel_IsNotCheckedForTheChain()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var deep = new ListItem("⚹", Chain(f.Sans, f.Dejavu));
        var second = new ListItem("b");
        second.AddChild(deep);
        var first = new ListItem("a");
        first.AddChild(second);
        var list = new ListElement();
        list.Add(first);
        f.Doc.Add(list);

        Assert.NotEmpty(ShowLines(Save(f.Doc)));
    }

    // ── each element ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AChainedStyle_WorksInAHeading_AListItemAndItsMarker_ACellAndTheBands()
    {
        var f = Setup();
        var style = Chain(f.Sans, f.Dejavu);
        f.Doc.Add(new Heading("h☉", style));
        var list = new ListElement { DefaultStyle = style };
        list.Add("l☉");
        f.Doc.Add(list);
        var table = new TableElement().SetColumnWidths(200);
        table.AddRow().AddCell(new Cell("c☉") { Style = style });
        f.Doc.Add(table);
        f.Doc.SetHeader("H☉", style);
        f.Doc.SetFooter("F☉", style);
        var pdf = Save(f.Doc);

        Assert.Equal(5, ShowLines(pdf).Count(l => l == "<0EE1> Tj"));
        Assert.Empty(f.Doc.Diagnostics);
    }

    [Fact]
    public void ACellLine_ThatEndsInTheFallback_StartsTheNextLineInThePrimaryAgain()
    {
        var f = Setup();
        var table = new TableElement().SetColumnWidths(30);
        table.AddRow().AddCell(new Cell("a☉ a") { Style = Chain(f.Sans, f.Dejavu) });
        f.Doc.Add(table);
        var tf = TfLines(Save(f.Doc));

        Assert.Equal("/TT1 12 Tf", tf[^1]);
    }

    [Fact]
    public void AColumnIsSizedByTheChainedWidthOfItsWord()
    {
        var f = Setup();
        var plain = new TableElement();
        plain.AddRow().AddCell(new Cell("☉☉☉") { Style = new TextStyle { FontRef = f.Dejavu } });
        var chained = new TableElement();
        chained.AddRow().AddCell(new Cell("☉☉☉") { Style = Chain(f.Sans, f.Dejavu) });
        f.Doc.Add(plain);
        f.Doc.Add(chained);
        var tm = Operators(Save(f.Doc), " Tm");
        Assert.Equal(2, tm.Count);
    }

    [Fact]
    public void JustifiedStandardFourteenText_WithAFallbackCharacter_UsesTwAndOneTmPerFragment()
    {
        var f = Setup();
        var style = new TextStyle { Font = Standard14.Helvetica, FallbackFonts = [f.Dejavu] };
        var words = string.Join(" ", Enumerable.Repeat("word☉ mark", 24));
        f.Doc.Add(new Paragraph(words, style) { Alignment = HorizontalAlignment.Justify });
        var pdf = Save(f.Doc);

        Assert.Contains(Operators(pdf, " Tw"), l => l != "0 Tw");

        // One Tm per line, whatever the number of pieces on it, and a Tf wherever the font changes.
        var pieces = Regex.Matches(Content(pdf), "<0EE1> Tj").Count;
        Assert.True(pieces >= 24);
        Assert.True(Operators(pdf, " Tm").Count < pieces);
    }

    [Fact]
    public void JustifiedEmbeddedText_SwitchesFontsInsideTheTokens()
    {
        var f = Setup();
        var words = string.Join(" ", Enumerable.Repeat("word☉ mark", 24));
        f.Doc.Add(new Paragraph(words, Chain(f.Sans, f.Dejavu)) { Alignment = HorizontalAlignment.Justify });
        var pdf = Save(f.Doc);

        Assert.Contains("/TT2 12 Tf", TfLines(pdf));
        Assert.Contains("<0EE1> Tj", ShowLines(pdf));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheChainWorksWithAndWithoutLongWordBreaksAtPlaces(bool breakAtPlaces)
    {
        var f = Setup();
        f.Doc.BreakLongWordsAtPlaces = breakAtPlaces;
        f.Doc.Add(new Paragraph("a☉b ☽", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        Assert.Equal(["<0044> Tj", "<0EE1> Tj", "<00450003> Tj", "<0F15> Tj"], ShowLines(pdf));
    }

    [Fact]
    public void ADroppedTableTrial_LeavesNoGlyphZeroInThePrimarysToUnicodeMap()
    {
        var f = Setup(PdfConformance.PdfA2u);
        var table = new TableElement().SetColumnWidths(150);
        table.AddRow().AddCell(new Cell("a\tb ☉") { Style = Chain(f.Sans, f.Dejavu) });
        f.Doc.Add(table);
        var maps = BfcharLines(Save(f.Doc));

        Assert.DoesNotContain("<0000> <FFFD>", maps);
    }

    [Fact]
    public void AStandardFourteenPrimary_ReportsAnUncoveredCharacterWithTheFontsTried()
    {
        var f = Setup();
        f.Doc.Add(new Paragraph("a\u26B9", new TextStyle { Font = Standard14.Helvetica, FallbackFonts = [f.Dejavu] }));
        Save(f.Doc);

        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.UnencodableCharacter, item.Code);
        Assert.Equal(
            "U+26B9 is not in WinAnsiEncoding or in its fallback fonts DejaVuSans (TT2) and is written as '?' for each UTF-16 code unit.",
            item.Message);
    }

    [Fact]
    public void TwoChainsOnOnePrimary_ShareOneItem_ThatNamesTheFirstChain()
    {
        var f = Setup();
        var serif = f.Doc.UseTrueTypeFont(Bytes("LiberationSerif-Regular.ttf"));
        f.Doc.Add(new Paragraph("\u26B9", Chain(f.Sans, serif)));
        f.Doc.Add(new Paragraph("\u26B9", Chain(f.Sans, f.Dejavu)));
        Save(f.Doc);

        var item = Assert.Single(f.Doc.Diagnostics);
        Assert.Contains("LiberationSerif (TT3)", item.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("DejaVuSans", item.Message, StringComparison.Ordinal);
        Assert.Equal(2, item.Count);
    }

    [Fact]
    public void AnAutoColumn_IsSizedByTheChainedWidthOfItsWord()
    {
        // The column of the chained cell is as wide as the column of a cell set wholly in DejaVuSans,
        // whose three symbols are 896 wide each. A measurement in the primary alone would take
        // glyph 0 for each of them, which is 750 wide.
        double SecondColumnX(bool chained)
        {
            var f = Setup(PdfConformance.None);
            var table = new TableElement();
            var row = table.AddRow();
            row.AddCell(new Cell("\u2609\u2609\u2609")
            {
                Style = chained ? Chain(f.Sans, f.Dejavu) : new TextStyle { FontRef = f.Dejavu },
            });
            row.AddCell("x");
            f.Doc.Add(table);
            var tms = Operators(Save(f.Doc), " Tm");
            return double.Parse(tms[1].Split(' ')[4], CultureInfo.InvariantCulture);
        }

        Assert.Equal(SecondColumnX(chained: false), SecondColumnX(chained: true), 6);
    }

    [Fact]
    public void AMixedWordThatDoesNotFitBesideTheFirstWord_MovesToTheNextLineWhole()
    {
        var f = Setup(PdfConformance.None);
        // A 200 pt page with 72 pt margins leaves 56 pt. "aaaaa" is 33.4 wide, a space 3.3 and
        // the word a + U+2609 + b 24.1, so it does not fit beside the first word, and every
        // prefix up to a + U+2609 (17.4) would.
        f.Doc.PageSize = new PdfRectangle(0, 0, 200, 200);
        f.Doc.Add(new Paragraph("aaaaa a\u2609b", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        Assert.Equal(2, Operators(pdf, " Tm").Count);
        var shows = ShowLines(pdf);
        Assert.Equal(["<00440044004400440044> Tj", "<0044> Tj", "<0EE1> Tj", "<0045> Tj"], shows);
    }

    // ── cost, measured by counters ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(16)]
    [InlineData(64)]
    public void LookupsPerScalar_AreTheIndexOfTheCoveringEntryPlusOne(int k)
    {
        var f = Setup();
        // k - 1 duplicate handles of a font that lacks the scalar, then the one that has it.
        var chain = Enumerable.Repeat(f.Sans, k - 1).Append(f.Dejavu).ToArray();
        var style = new TextStyle { FontRef = f.Sans, FallbackFonts = chain };
        var text = new string('☉', 10_000);

        var before = FontPieces.Lookups;
        var width = style.MeasureString(text);
        Assert.Equal(10_000 * (k + 1), FontPieces.Lookups - before);
        Assert.Equal(10_000 * 12 * 0.896, width, 3);
    }

    [Fact]
    public void ADuplicateEntry_WritesTheBytesOfTheDeduplicatedChain()
    {
        var one = Setup();
        one.Doc.Add(new Paragraph("a☉b", Chain(one.Sans, one.Dejavu)));
        var two = Setup();
        two.Doc.Add(new Paragraph("a☉b", Chain(two.Sans, two.Sans, two.Dejavu, two.Dejavu)));

        Assert.Equal(Content(Save(one.Doc)), Content(Save(two.Doc)));
    }

    [Fact]
    public void NoLayoutSite_MeasuresThroughTheFontReferenceDirectly()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "VellumPdf.slnx")))
            root = Path.GetDirectoryName(root);
        Assert.NotNull(root);

        var layout = Path.Combine(root, "src", "VellumPdf.Layout");
        var offenders = Directory.EnumerateFiles(layout, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && Path.GetFileName(p) is not ("TextStyle.cs" or "FontReference.cs"))
            .Where(p => File.ReadAllLines(p).Any(l => !l.TrimStart().StartsWith("///", StringComparison.Ordinal) && l.Contains("FontRef.MeasureString(", StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(offenders);
    }

    // ── oracles ──────────────────────────────────────────────────────────────────────────────

    private static string Extract(byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("pdftotext", ["-enc", "UTF-8", path, "-"], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdftotext");
        Assert.True(exit == 0 && !timedOut, $"pdftotext exit {exit}: {stderr}");
        return text;
    }

    [Fact]
    public void TextExtraction_ReturnsTheCharacters_OfBothFonts()
    {
        var f = Setup(PdfConformance.PdfA2u);
        f.Doc.Add(new Paragraph("a☉b ☽", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);

        Assert.Contains("/TT2 12 Tf", TfLines(pdf));
        Assert.Contains("<0EE1> Tj", ShowLines(pdf));
        Assert.Equal("a☉b ☽", Extract(pdf).Trim());
    }

    [Theory]
    [InlineData("2u", PdfConformance.PdfA2u)]
    [InlineData("ua1", PdfConformance.PdfUA1)]
    public void VeraPdf_AcceptsAChainedDocument(string flavour, PdfConformance claim)
    {
        var f = Setup(claim);
        f.Doc.Add(new Paragraph("a☉b ☽", Chain(f.Sans, f.Dejavu)));
        var pdf = Save(f.Doc);
        Assert.Contains("<0EE1> Tj", ShowLines(pdf));

        if (!ExternalTool.TryRun("verapdf", ["--version"], out _, out _, out _, out _))
            OracleGate.Unavailable("verapdf");
        var report = VeraPdf(flavour, pdf);
        Assert.Contains("isCompliant=\"true\"", report, StringComparison.Ordinal);
    }
}
