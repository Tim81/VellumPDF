// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// A list that holds no item below its second level, and whose nested markers a font encodes,
/// saves the bytes it saved before items below the second level were drawn (#483) and before the
/// nested marker was chosen by font (#545). The values were recorded on the commit before both, so
/// a difference here means the output of an existing input moved. The nested unordered list in a
/// Standard 14 font is the one input that is meant to move, and in it the text of a nested item
/// moves too where the indent is smaller than the wider marker; the marker rows pin what it writes.
/// </summary>
public sealed class ListNestingByteIdentityTests
{
    private static Document Build(ListStyle style, double indent, double width, string shape, bool tagged)
    {
        var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            Tagged = tagged,
            Language = "en",
            PageSize = new PdfRectangle(0, 0, width, 200),
            Margins = new EdgeInsets(10),
        };
        var textStyle = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9 };
        var list = new ListElement(style) { Indent = indent, DefaultStyle = textStyle };
        switch (shape)
        {
            case "flat3":
                list.Add("one").Add("two words here").Add("three");
                break;
            case "flat40":
                for (var i = 0; i < 40; i++) list.Add("entry number " + i);
                break;
            case "nested1x3":
                list.Add(new ListItem("parent").AddChild("c1").AddChild("c2 with several words in it").AddChild("c3"));
                list.Add("tail");
                break;
            case "nested30":
                {
                    var parent = new ListItem("parent");
                    for (var i = 0; i < 30; i++) parent.AddChild("child " + i);
                    list.Add(parent);
                    list.Add(new ListItem("second").AddChild("only child"));
                    break;
                }
            case "nestedRuns":
                list.Add(new ListItem([new TextRun("bold ", new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9 }), new TextRun("run", textStyle)]).AddChild(new ListItem([new TextRun("child run", textStyle)])));
                break;
        }

        doc.Add(list);
        return doc;
    }

    private static string Hash(Document doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return NormalisedSha256(ms.ToArray());
    }

    [Theory]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
    [InlineData(ListStyle.Unordered, 20.0, 120.0, "flat3", true, "B2BB1EBDF4B340A30E3037C4BFAD3CD2C357D2FD061C3972A97F914C2F5D4B0E")]
    [InlineData(ListStyle.Unordered, 5.0, 300.0, "flat40", false, "1A046B57D7DF3D4A9A0EBE439407840EA4A7AFB19C900461CAE2ED7E701C818F")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 300.0, "nested30", false, "3AF266F713586AC3524896ACA0F1E6FC6511836D79F862F75BB58D475811D48D")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 120.0, "flat3", true, "94C8D4B62B95A1C370FC44119B5C51D684C06BDCBFAC46D3D088E5B716EE2A7B")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 120.0, "nestedRuns", false, "9E0E1E130E2D7B6AB4E30F07DDA29F459014ABB6C7904EED62E9533DC93C4C33")]
    [InlineData(ListStyle.OrderedDecimal, 5.0, 300.0, "nested1x3", true, "B6424AA258774CE9571A32F63584BF6A0E21325461933BA4AA8AB5D0F4121289")]
    [InlineData(ListStyle.OrderedDecimal, 5.0, 300.0, "flat40", false, "8C01D9C43B88555ED5C9B2BE572ABA0697A75BC7CED7CF28963419431BD03AB1")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 300.0, "nested30", false, "46859EC20F03CB63E3FFF61B18CB8E641DFA6E16241B68AECC972F2BB17B1DE2")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 120.0, "flat3", true, "B701EBA225ABCE7DE4A61FDF58A21E2F7149A886281FF4CDC1D2DE28102CB495")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 120.0, "nestedRuns", false, "6D83977B6EBFA1D7DA1822F7B510DF31D911E4719FE200EA1360E44B285C5CDC")]
    [InlineData(ListStyle.OrderedAlpha, 5.0, 300.0, "nested1x3", true, "66C3DCFBDE860D47C71D23D333057B5DBC080BDF67D6DDA2438D2D51C6D7C8B4")]
    [InlineData(ListStyle.OrderedAlpha, 5.0, 300.0, "flat40", false, "AFBAB2444543D9D46A0A37BEE6C3DC7E8E44920648E5D33868E163502631CBAF")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 300.0, "nested30", false, "E5F8018CBCEB2FE5809F1B070B5D8CB12926F53B7D4388BB7BE6A6CDA99D2080")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 120.0, "flat3", true, "38691930940695BBDCEB4E741F522262C0D49EF5352C8F07717363264563AB4E")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 120.0, "nestedRuns", false, "B38B979957984740B72B7E0012D541D19A67EB1DD67CF861E018EEFAFB45E170")]
    [InlineData(ListStyle.OrderedRoman, 5.0, 300.0, "nested1x3", true, "C94CC2DC60B485690E41789393444900626534D5DF0657E584EE7A504885E9B1")]
    [InlineData(ListStyle.OrderedRoman, 5.0, 300.0, "flat40", false, "D933CE3F7F50D568F147F0E8E06C8A240D032B94C65C7A2F048AFE0D99025F61")]
    public void ADocumentOfAtMostTwoLevels_keepsItsBytes(ListStyle style, double indent, double width, string shape, bool tagged, string expected) =>
        Assert.True(expected == Hash(Build(style, indent, width, shape, tagged)), $"computed {Hash(Build(style, indent, width, shape, tagged))}");

    private sealed class CallerRenderer : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => LayoutResult.Full(context.Area.WithHeight(1));

        public void Draw(DrawContext ctx)
        {
        }
    }

    // The two levels of a list draw as they always did, loops included: an item that is its own
    // child is drawn at both, and a loop of two draws the second item under the first. The hashes
    // were recorded on the commit before items below the second level were drawn, in a list the
    // document lays out as it was before the placement fixes (a renderer of the caller's follows
    // it) and in one it does not. A loop cut at level 2 would drop a marker and a line of text from
    // the content stream, so every row would change, and the drawn texts are read back as well.
    [Theory]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    [InlineData("self", false, "1DBCE52FD05A3C520F64AD8B219E5D47B377FCF8A17DB0F536C6C50270AE1F0E", "1. alpha 1. alpha")]
    [InlineData("self", true, "1DBCE52FD05A3C520F64AD8B219E5D47B377FCF8A17DB0F536C6C50270AE1F0E", "1. alpha 1. alpha")]
    [InlineData("two", false, "CF4310F5F6468C11CFC24459705EC854B1F2E12C8362DAB743C43E495DE5FC3A", "1. alpha 1. bravo")]
    [InlineData("two", true, "CF4310F5F6468C11CFC24459705EC854B1F2E12C8362DAB743C43E495DE5FC3A", "1. alpha 1. bravo")]
    [InlineData("twoAtTheTop", false, "AD7C714853857BB3396FC59C207D4EDE492D6E9B38EF09488E8D4D04C94B14C5", "1. alpha 1. bravo 2. bravo 1. alpha")]
    [InlineData("twoAtTheTop", true, "AD7C714853857BB3396FC59C207D4EDE492D6E9B38EF09488E8D4D04C94B14C5", "1. alpha 1. bravo 2. bravo 1. alpha")]
    public void ALoopWithinTheFirstTwoLevels_keepsItsBytes(string shape, bool laidOutAsBefore, string expected, string drawn)
    {
        var textStyle = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9 };
        ListItem alpha = new("alpha", textStyle), bravo = new("bravo", textStyle);
        switch (shape)
        {
            case "self":
                alpha.AddChild(alpha);
                break;
            default:
                alpha.AddChild(bravo);
                bravo.AddChild(alpha);
                break;
        }

        using var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            PageSize = new PdfRectangle(0, 0, 600, 400),
            Margins = new EdgeInsets(10),
        };
        doc.Add(new ListElement(ListStyle.OrderedDecimal, shape == "twoAtTheTop" ? [alpha, bravo] : [alpha]) { DefaultStyle = textStyle });
        if (laidOutAsBefore) doc.Add(new CallerRenderer());
        using var ms = new MemoryStream();
        doc.Save(ms);
        var pdf = ms.ToArray();

        var shown = ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(pdf));
        Assert.Equal(drawn, string.Join(' ', shown.Select(p => p.Text)));
        Assert.True(expected == NormalisedSha256(pdf), $"computed {NormalisedSha256(pdf)}");
    }

    // A loop within the first two levels of a list that follows another list. The size bound of the
    // document counted the loop until its cap and turned every list into the twin, so the second
    // list lost the text of its level-2 item. The hashes were recorded on the commit before items
    // below the second level were drawn; the page is narrow so that the clamp applies.
    [Theory]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    [InlineData("self", false, "5BB7152B41AFF1D1B28133E232E641D2F6A592D9ACE5D3785C1D7F0DCB573C7D", "1. first list item 2. second 1. alpha 1. alpha 2. tail item")]
    [InlineData("two", false, "9DA009056434E12FED4F2F7DF76236A9234DC6D10FA0FDBDD6876A039C7FA2C4", "1. first list item 2. second 1. alpha 1. bravo 2. tail item")]
    [InlineData("self", true, "010E6456A062514B91149D00DC4A8CE636A3A257D905AC798F6BFC06D00A22D9", "1. first list item 2. second 1. alpha 1. 2. tail item")]
    [InlineData("two", true, "010E6456A062514B91149D00DC4A8CE636A3A257D905AC798F6BFC06D00A22D9", "1. first list item 2. second 1. alpha 1. 2. tail item")]
    public void ALoopWithinTheFirstTwoLevels_ofASecondList_keepsItsBytes(string shape, bool laidOutAsBefore, string expected, string drawn)
    {
        var textStyle = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9 };
        ListItem alpha = new("alpha", textStyle), bravo = new("bravo", textStyle);
        alpha.AddChild(shape == "self" ? alpha : bravo);
        if (shape == "two") bravo.AddChild(alpha);

        using var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            PageSize = new PdfRectangle(0, 0, 120, 200),
            Margins = new EdgeInsets(10),
        };
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [new ListItem("first list item", textStyle), new ListItem("second", textStyle)]) { Indent = 60, DefaultStyle = textStyle });
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [alpha, new ListItem("tail item", textStyle)]) { Indent = 60, DefaultStyle = textStyle });
        if (laidOutAsBefore) doc.Add(new CallerRenderer());
        using var ms = new MemoryStream();
        doc.Save(ms);
        var pdf = ms.ToArray();

        var shown = ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(pdf));
        Assert.Equal(drawn, string.Join(' ', shown.Select(p => p.Text)));
        Assert.True(expected == NormalisedSha256(pdf), $"computed {NormalisedSha256(pdf)}");
    }

    // The text of an item the layout skips must not count in the size the document reads: the list
    // after another list holds an item at level 3 whose marker has no room, with a long text or with
    // many children, and the document read it as a list near the continuation limit and laid both
    // lists out as their twin, which dropped the text of a level-2 item. The hash was recorded on the
    // commit before items below the second level were drawn.
    [Theory]
    [InlineData("short", 0)]
    [InlineData("long", 0)]
    [InlineData("short", 40_000)]
    public void AnItemTheLayoutSkipsAtLevel3_doesNotChangeTheBytesOfTheFirstTwoLevels(string text, int children)
    {
        var textStyle = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9 };
        var skipped = new ListItem(text == "long" ? "A " + string.Join(" ", Enumerable.Range(0, 10_000).Select(i => "w" + i)) : "A", textStyle);
        for (var i = 0; i < children; i++) skipped.AddChild(new ListItem("c", textStyle));

        using var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            PageSize = new PdfRectangle(0, 0, 400, 400),
            Margins = new EdgeInsets(10),
        };
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [new ListItem("P", textStyle).AddChild(new ListItem("child of the first list", textStyle))]) { Indent = 190, DefaultStyle = textStyle });
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [new ListItem("T", textStyle).AddChild(new ListItem("S", textStyle).AddChild(skipped))]) { Indent = 190, DefaultStyle = textStyle });
        using var ms = new MemoryStream();
        doc.Save(ms);
        var pdf = ms.ToArray();

        var shown = ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(pdf));
        Assert.Equal("1. P 1. child of the first list 1. T 1. S", string.Join(' ', shown.Select(p => p.Text)));
        // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
        Assert.True("4FB49616C2738FEF2A1166ADE2C7E18556E2C490BF8901ED76A45E1892A53A63" == NormalisedSha256(pdf), $"computed {NormalisedSha256(pdf)}");
        Assert.Equal(1, Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn).Count);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.ListIndentClampSkipped);
    }

    // An indent so negative that the position of a deep level overflows to -Infinity. The first two
    // levels use the indent itself, so they were drawn and the file was valid; a level whose
    // position is not a number is skipped and reported, not thrown from the save.
    [Theory]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    [InlineData(-1e308, 3, "26DD99D190A46F71CAB60C02D7E77BE3034B53F8596EC1F719EF2C635C55D2B1")]
    [InlineData(-9e307, 4, "84E841EA5623AF4061F9616F2F85CF3DB84571AAA8A1E729C81C2787FEBB376F")]
    public void ANegativeIndentThatOverflowsBelowTheSecondLevel_keepsTheBytesOfTheFirstTwo(double indent, int levels, string expected)
    {
        var textStyle = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 9 };
        ListItem? below = null;
        for (var level = levels - 1; level >= 0; level--)
        {
            var item = new ListItem($"L{level:00}", textStyle);
            if (below is not null) item.AddChild(below);
            below = item;
        }

        using var doc = new Document
        {
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
            PageSize = new PdfRectangle(0, 0, 400, 400),
            Margins = new EdgeInsets(10),
        };
        doc.Add(new ListElement(ListStyle.OrderedDecimal, [below!]) { Indent = indent, DefaultStyle = textStyle });
        using var ms = new MemoryStream();
        doc.Save(ms);
        var pdf = ms.ToArray();

        Assert.True(expected == NormalisedSha256(pdf), $"computed {NormalisedSha256(pdf)}");
        var report = Assert.Single(doc.Diagnostics);
        Assert.Equal(LayoutDiagnosticCode.NestedListLevelsNotDrawn, report.Code);
        Assert.Equal(1, report.Count);
    }

    [Fact]
    public void ANestedUnorderedList_inAStandard14Font_changesOnlyTheNestedMarker()
    {
        // The marker is one byte before and one byte after, and here the lines of both are written
        // at the same coordinates: the indent of 20 points is wider than either marker in Helvetica
        // at 9 points. Where the indent is smaller than the wider of the two markers and the two
        // differ in width (Helvetica-Bold at an indent of 5 points), the text of the nested item
        // follows the marker's width, so it starts elsewhere.
        using var doc = Build(ListStyle.Unordered, 20, 300, "nested1x3", tagged: false);
        using var ms = new MemoryStream();
        doc.Save(ms);

        var shown = ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(ms.ToArray()));

        // Parent, three children and the tail: a bullet, three markers one level in, a bullet.
        var markers = shown.Where(p => p.Text.Length == 1).Select(p => p.Text[0]).ToList();
        Assert.Equal(['\u0095', '\u0096', '\u0096', '\u0096', '\u0095'], markers);
        Assert.Empty(doc.TextEncodingWarnings);
    }
}
