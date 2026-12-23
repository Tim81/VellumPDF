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
    [InlineData(ListStyle.Unordered, 20.0, 120.0, "flat3", true, "EA906AEA179282AF92AAABC869B1982E8157EF426ED6EB57CF001BFB803B41C4")]
    [InlineData(ListStyle.Unordered, 5.0, 300.0, "flat40", false, "366328BA02439AF28701C85BB4C1582117130407E9A6C954E949479DA453713F")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 300.0, "nested30", false, "46A064F3CF99D322C60B9B0E93AAC7086278F338579DFC203B68839B6CDFF597")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 120.0, "flat3", true, "BD5FA8520CD7A5792AC5595466D4F29A3B3091B5E23EE7E88F293F9D69521919")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 120.0, "nestedRuns", false, "C236EF0880B06B0360551BAE5FB914A3B406D184041A2E6260A206C7A988AA53")]
    [InlineData(ListStyle.OrderedDecimal, 5.0, 300.0, "nested1x3", true, "E104E0F87B4FB8F406C69448F5BEFA6E51F47FE430048EAE7D6A1B62AFCD39D1")]
    [InlineData(ListStyle.OrderedDecimal, 5.0, 300.0, "flat40", false, "15D97EB86D519D4C6BE2B627EE6AFA3A1A5B6BEB425842F0461DB3B2EB45A262")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 300.0, "nested30", false, "A65879F409948991439AE62417760BDEB1CDAF70CF5AE3E507A1D3DC06A8ADCD")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 120.0, "flat3", true, "9150BAA64451EDC082BE54915D28D5393E4F8DB563BCB3BCD7F020F24C629149")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 120.0, "nestedRuns", false, "05640791060E9F10C0099E3524794941596F540840403DCE013E8BB37B428F68")]
    [InlineData(ListStyle.OrderedAlpha, 5.0, 300.0, "nested1x3", true, "0D05261227E13520035FC0C05957658D930630758DF3EB08606F7EEE00A86A74")]
    [InlineData(ListStyle.OrderedAlpha, 5.0, 300.0, "flat40", false, "82D1B165EA220E9AAC1A3D950E680127D27FDD96088CD14FD6FED7F09EA70C0D")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 300.0, "nested30", false, "4615BCFCC43E5D669B1ADD48F4B645A4DE29DD5DE6346949F22D3DBAB19E27A3")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 120.0, "flat3", true, "F2934E7C224BC5ADBDA69A772FB28016F429C4E86119AE1D3CAE0BEB8BB1744C")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 120.0, "nestedRuns", false, "8CB338F0BE2509384BEBB51CD12EF26EF8485C0BB9F22E1FBA6CBAC26BCE24AE")]
    [InlineData(ListStyle.OrderedRoman, 5.0, 300.0, "nested1x3", true, "A724FBFD92861594C59FF2FEB68A326E1FB4CC33E9233DB0699586F97BCDCC74")]
    [InlineData(ListStyle.OrderedRoman, 5.0, 300.0, "flat40", false, "C46EC42EAD58A23656553BCAB9603594995685CBCCBCA633DFD564C982924479")]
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
