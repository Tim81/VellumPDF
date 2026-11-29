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
    [InlineData(ListStyle.Unordered, 20.0, 120.0, "flat3", true, "633A67F0BAF31F6AE69108949CD44BAD6A6EDB019B71BF94A551191BF5B9A67B")]
    [InlineData(ListStyle.Unordered, 5.0, 300.0, "flat40", false, "C4E65051CAB7D21ACF3F6F426C91D4F1F5F7367DC6003EF64F61597A1D05EF2F")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 300.0, "nested30", false, "794274726ADF20929DBA1646B4DC183D361611A64A766C168BA44A2954D95B3B")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 120.0, "flat3", true, "8E1FB34669197090145214CDED309E71BACBB2FFE8D9235EEC95D38DFE765ADC")]
    [InlineData(ListStyle.OrderedDecimal, 20.0, 120.0, "nestedRuns", false, "9EB48D5BC12AD6DCED1171D765C0A0539012DC67FACCD87ADDECB18F6D2EC007")]
    [InlineData(ListStyle.OrderedDecimal, 5.0, 300.0, "nested1x3", true, "5706B0AD2796D7D72D4D912ADED4BF4695D03C5E8355DFDC33D74E39DC6506F6")]
    [InlineData(ListStyle.OrderedDecimal, 5.0, 300.0, "flat40", false, "14820C0A04DC65461B37314BB1BFDA7D565A632F4FD61953958BAC68DDF8C351")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 300.0, "nested30", false, "6C82A4FB46C9D08B1BCB139B78F7855A939A3C9DB232AA9581902B4263C823DF")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 120.0, "flat3", true, "3C401B628E9F410D8A126E2F7299D6B3BB65FC0B937AA53AA02FC06C16262A62")]
    [InlineData(ListStyle.OrderedAlpha, 20.0, 120.0, "nestedRuns", false, "0C3ACFD18541EF87210FFA2AC6203552FD5629980D247E11F11EF0DF283D7CD1")]
    [InlineData(ListStyle.OrderedAlpha, 5.0, 300.0, "nested1x3", true, "0686E748EF69760DAA6D7A6743D4DFD1659C2049736E67035D675B4FCE33FDCA")]
    [InlineData(ListStyle.OrderedAlpha, 5.0, 300.0, "flat40", false, "2FA43A3538A8FF4DB1EAA1211347D3909119E0E99447558528C9C53D522ADD8F")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 300.0, "nested30", false, "2AF5EF033450344781A49CF7CC4643F45F13327C1B8EA00400CC9F36CEC653D6")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 120.0, "flat3", true, "D1B4F77F2C0CD8276D416E708248B23D039FA5A6C5F5ECFBB485506538D18C33")]
    [InlineData(ListStyle.OrderedRoman, 20.0, 120.0, "nestedRuns", false, "645659FD8271C6A3930CB1227C35759805BAEBF66302AA0FD3C2A289B1676F67")]
    [InlineData(ListStyle.OrderedRoman, 5.0, 300.0, "nested1x3", true, "E7DFDF228F4E49CF9D77C9ABE8E8CD0B3DC94D9272B3B036E4AF44929EE28395")]
    [InlineData(ListStyle.OrderedRoman, 5.0, 300.0, "flat40", false, "CAACC50F137CA7AEFDA11198B0845DCBEAE21E7C6F8C75F53268848468390013")]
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
    [InlineData("self", false, "0771D16EF7E91609681D867A2FB70808D78D93ABD0675E6B910869E901990CC5", "1. alpha 1. alpha")]
    [InlineData("self", true, "0771D16EF7E91609681D867A2FB70808D78D93ABD0675E6B910869E901990CC5", "1. alpha 1. alpha")]
    [InlineData("two", false, "058B8A329E33B44E2E27A72546A32134EF31B90E894307669085CE0F205B503F", "1. alpha 1. bravo")]
    [InlineData("two", true, "058B8A329E33B44E2E27A72546A32134EF31B90E894307669085CE0F205B503F", "1. alpha 1. bravo")]
    [InlineData("twoAtTheTop", false, "80E403975C7F788913564D41B584D3028EC36DBF4CB863ACD1FA4C9F76BD5251", "1. alpha 1. bravo 2. bravo 1. alpha")]
    [InlineData("twoAtTheTop", true, "80E403975C7F788913564D41B584D3028EC36DBF4CB863ACD1FA4C9F76BD5251", "1. alpha 1. bravo 2. bravo 1. alpha")]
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
    [InlineData("self", false, "110D1D00A41ABDFE7DD8A57600E8A08042F383B35DA09309CF441A650F4C5E29", "1. first list item 2. second 1. alpha 1. alpha 2. tail item")]
    [InlineData("two", false, "4CB80D1B1ED6181ED4FC6775A869005D8C2CFA0D760FF21D8420FFFA824BBE94", "1. first list item 2. second 1. alpha 1. bravo 2. tail item")]
    [InlineData("self", true, "E41B517B7B269BC6A47668DBEE9DDCC550206BEBB8393816A05F292C3ABEA523", "1. first list item 2. second 1. alpha 1. 2. tail item")]
    [InlineData("two", true, "E41B517B7B269BC6A47668DBEE9DDCC550206BEBB8393816A05F292C3ABEA523", "1. first list item 2. second 1. alpha 1. 2. tail item")]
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
        Assert.True("901469903AF1A2A122D1A5E0F269EA7E2ACF4CD8DE78137333735F479427B6E8" == NormalisedSha256(pdf), $"computed {NormalisedSha256(pdf)}");
        Assert.Equal(1, Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.NestedListLevelsNotDrawn).Count);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.ListIndentClampSkipped);
    }

    // An indent so negative that the position of a deep level overflows to -Infinity. The first two
    // levels use the indent itself, so they were drawn and the file was valid; a level whose
    // position is not a number is skipped and reported, not thrown from the save.
    [Theory]
    [InlineData(-1e308, 3, "7C4A7F32EB4684EA89CB66539ACF7A5B50F5C38FE8BB98E1A065A5C6D53D180F")]
    [InlineData(-9e307, 4, "D8E6261388D5E3A1E6D079D1D5BE7C664022D6DB9A06511D6EF6502C3499CED5")]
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
