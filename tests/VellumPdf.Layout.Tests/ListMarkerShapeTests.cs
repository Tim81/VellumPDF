// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.TestSupport;
using static VellumPdf.Layout.Tests.FontReportSupport;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// The unordered styles that name their marker (#302): the character where a font of the item has it,
// a path where none does, and no marker for UnorderedNone.
public sealed class ListMarkerShapeTests
{
    [Fact]
    public void TheFourNewStylesFollowTheUppercaseOnes() =>
        Assert.Equal(
            [(6, "UnorderedDisc"), (7, "UnorderedCircle"), (8, "UnorderedSquare"), (9, "UnorderedNone")],
            Enum.GetValues<ListStyle>().Where(s => (int)s > 5).Select(s => ((int)s, s.ToString())));

    [Theory]
    [InlineData(ListStyle.UnorderedDisc, "\u2022")]
    [InlineData(ListStyle.UnorderedCircle, "\u25E6")]
    [InlineData(ListStyle.UnorderedSquare, "\u25AA")]
    [InlineData(ListStyle.UnorderedNone, "")]
    public void FormatMarkerGivesOneMarkerForEveryIndex(ListStyle style, string marker)
    {
        var list = new ListElement(style);

        Assert.All(new[] { -1, 0, 1, 27 }, i => Assert.Equal(marker, list.FormatMarker(i)));
    }

    // Size 10, a 200 point page with a 20 point margin: the first baseline is at y 170, the marker's
    // centre 3 points above it and 1.75 points into its 3.5 point advance.
    [Theory]
    [InlineData(ListStyle.UnorderedSquare, Standard14.Helvetica, "20.5 171.75 2.5 2.5 re\nf")]
    [InlineData(ListStyle.UnorderedCircle, Standard14.Helvetica, "0.5 w\n22.75 173 m")]
    [InlineData(ListStyle.UnorderedDisc, Standard14.Symbol, "23 173 m")]
    [InlineData(ListStyle.UnorderedDisc, Standard14.ZapfDingbats, "23 173 m")]
    [InlineData(ListStyle.UnorderedCircle, Standard14.ZapfDingbats, "22.75 173 m")]
    [InlineData(ListStyle.UnorderedSquare, Standard14.Symbol, "20.5 171.75 2.5 2.5 re\nf")]
    public void AFontWithoutTheCharacterGetsThePath(ListStyle style, Standard14 font, string operators)
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = font, FontSize = 10 };
        doc.Add(new ListElement(style) { DefaultStyle = text }.Add("item", text));

        var content = Content(doc);

        Assert.Contains(operators, content, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(content, @"\bT[jJ]\b"));
        // An untagged file marks nothing.
        Assert.DoesNotContain("BMC", content, StringComparison.Ordinal);
        Assert.Empty(doc.TextEncodingWarnings);
    }

    [Fact]
    public void ADiscInHelveticaIsTheBulletCharacter()
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
        doc.Add(new ListElement(ListStyle.UnorderedDisc) { DefaultStyle = text }.Add("item", text));

        var content = Content(doc);

        Assert.Equal(2, Regex.Matches(content, @"\bTj\b").Count);
        Assert.DoesNotMatch(Path(), content);
    }

    [Theory]
    [InlineData(ListStyle.UnorderedDisc)]
    [InlineData(ListStyle.UnorderedCircle)]
    [InlineData(ListStyle.UnorderedSquare)]
    public void AnEmbeddedFontThatHasTheCharacterDrawsItAtEveryLevel(ListStyle style)
    {
        using var doc = Page(every: true);
        var text = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 10 };
        doc.Add(ThreeLevels(style, text));

        var content = Content(doc);
        var markers = Regex.Matches(content, @"(?m)^1 0 0 1 (20|40|60) \S+ Tm\r?\n<([0-9A-F]{4})> Tj");

        Assert.DoesNotMatch(Path(), content);
        Assert.Equal(["20", "40", "60"], markers.Select(m => m.Groups[1].Value));
        Assert.Single(markers.Select(m => m.Groups[2].Value).Distinct());
    }

    [Theory]
    [InlineData(true, "20.5 40.5 60.5")]
    [InlineData(false, "20.5 40.5")]
    public void APathIsTheSameShapeAtEveryLevel(bool every, string lefts)
    {
        using var doc = Page(every);
        var text = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
        doc.Add(ThreeLevels(ListStyle.UnorderedSquare, text));

        var squares = Regex.Matches(Content(doc), @"(\S+) \S+ 2\.5 2\.5 re").Select(m => m.Groups[1].Value);

        Assert.Equal(lefts.Split(' '), squares);
    }

    // With a chain the character is drawn by the first font of the chain that covers it, so the
    // path is for a character no font of the chain draws.
    [Theory]
    [InlineData(ListStyle.UnorderedCircle, Standard14.Helvetica)]
    [InlineData(ListStyle.UnorderedSquare, Standard14.Helvetica)]
    [InlineData(ListStyle.UnorderedCircle, Standard14.Courier)]
    [InlineData(ListStyle.UnorderedSquare, Standard14.TimesRoman)]
    public void AFallbackFontThatHasTheCharacterDrawsIt(ListStyle style, Standard14 primary)
    {
        using var doc = Page();
        var text = new TextStyle
        {
            FontRef = primary,
            FontSize = 10,
            FallbackFonts = [doc.UseTrueTypeFont(DejaVuBytes)],
        };
        doc.Add(new ListElement(style) { DefaultStyle = text }.Add("item", text));

        var content = Content(doc);

        Assert.DoesNotMatch(Path(), content);
        Assert.Single(Regex.Matches(content, @"<[0-9A-F]{4}> Tj"));
    }

    [Fact]
    public void AFallbackChainWithoutTheCharacterGetsThePath()
    {
        using var doc = Page();
        var text = new TextStyle
        {
            FontRef = Standard14.Helvetica,
            FontSize = 10,
            FallbackFonts = [doc.UseTrueTypeFont(AsciiOnlyFont.Cut(DejaVuBytes))],
        };
        doc.Add(new ListElement(ListStyle.UnorderedCircle) { DefaultStyle = text }.Add("item", text));

        Assert.Contains("0.5 w\n22.75 173 m", Content(doc), StringComparison.Ordinal);
    }

    // The character is read from the font the emitter would draw it in, so a font that lacks it
    // gets the path although it is embedded.
    [Fact]
    public void AnEmbeddedFontWithoutTheCharacterGetsThePath()
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = doc.UseTrueTypeFont(AsciiOnlyFont.Cut(DejaVuBytes)), FontSize = 10 };
        doc.Add(new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = text }.Add("item", text));

        var content = Content(doc);

        Assert.Contains("20.5 171.75 2.5 2.5 re\nf", content, StringComparison.Ordinal);
        Assert.Empty(doc.Diagnostics);
    }

    [Fact]
    public void APathTakesTheColourOfTheItem()
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10, Color = new ColorRgb(1, 0.5, 0) };
        doc.Add(new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = text }.Add("item", text));

        Assert.Contains("q\n1 0.5 0 rg\n20.5 171.75 2.5 2.5 re\nf\nQ", Content(doc), StringComparison.Ordinal);
    }

    // A size below zero is accepted (LayoutValidation.ValidateFontSize). The shape is mirrored, and
    // the line width stays non-negative (ISO 32000-1 8.4.3.2).
    [Theory]
    [InlineData(ListStyle.UnorderedSquare, Standard14.Helvetica, "19.4 189.9 -3 -3 re\nf")]
    [InlineData(ListStyle.UnorderedCircle, Standard14.Helvetica, "0.6 w\n16.7 188.4 m")]
    [InlineData(ListStyle.UnorderedDisc, Standard14.Symbol, "16.4 188.4 m")]
    public void ANegativeSizeWritesNoNegativeLineWidth(ListStyle style, Standard14 font, string operators)
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = font, FontSize = -12 };
        doc.Add(new ListElement(style) { DefaultStyle = text }.Add("item", text));

        var content = Content(doc);

        Assert.Contains(operators, content, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(?m)^-\S+ w\r?$", content);
    }

    [Theory]
    [InlineData(ListStyle.UnorderedDisc, 0d)]
    [InlineData(ListStyle.UnorderedCircle, 0d)]
    [InlineData(ListStyle.UnorderedSquare, 0d)]
    public void ASizeOfZeroDrawsNoPath(ListStyle style, double size)
    {
        using var doc = Page();
        doc.Tagged = true;
        var text = new TextStyle { FontRef = Standard14.Symbol, FontSize = size };
        doc.Add(new ListElement(style) { DefaultStyle = text }.Add("item", text));

        var content = Content(doc);

        Assert.DoesNotMatch(Path(), content);
        Assert.DoesNotMatch(@"(?m) w\r?$", content);
        Assert.DoesNotContain("/Artifact", content, StringComparison.Ordinal);
    }

    // A linked style links its item text, and a character marker with it. A path has no link.
    [Theory]
    [InlineData(ListStyle.UnorderedDisc, 2)]
    [InlineData(ListStyle.UnorderedSquare, 1)]
    public void OnlyACharacterMarkerOfALinkedStyleIsALink(ListStyle style, int links)
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10, LinkUri = "https://example.com" };
        doc.Add(new ListElement(style) { DefaultStyle = text }.Add("item", text));
        using var ms = new MemoryStream();
        doc.Save(ms);

        Assert.Equal(links, Regex.Matches(System.Text.Encoding.Latin1.GetString(ms.ToArray()), @"/Subtype\s*/Link\b").Count);
    }

    // Empty items, nested items and page ends at many heights, in the layout that moves entries and
    // in the one that keeps them (#688), which ListRenderer.Unclamped gives. Without its markers
    // an UnorderedNone list places what an Unordered one does.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AListWithoutMarkersPlacesItsTextWhereAnUnorderedOneDoes(bool keptEntries)
    {
        var splits = 0;
        for (var height = 60; height <= 200; height += 5)
        {
            var (bullets, bulletPages) = Placed(ListStyle.Unordered, height, keptEntries);
            var (none, nonePages) = Placed(ListStyle.UnorderedNone, height, keptEntries);

            Assert.Equal(bullets, none);
            Assert.Equal(bulletPages, nonePages);
            if (nonePages > 1) splits++;
        }

        Assert.True(splits > 0, "the construct: the list splits");
    }

    private static (List<(double, double, string)>, int) Placed(ListStyle style, int height, bool keptEntries)
    {
        using var doc = new LayoutDocument { PageSize = new PdfRectangle(0, 0, 300, height), Margins = new EdgeInsets(20) };
        var text = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
        var tall = new TextStyle { FontRef = text.FontRef, FontSize = 10, Leading = 30 };
        var list = new ListElement(style) { DefaultStyle = text };
        for (var i = 1; i <= 4; i++)
        {
            var item = new ListItem($"a{i}", text);
            item.AddChild(new ListItem("", text));
            item.AddChild(new ListItem($"c{i}", text));
            list.Add(item);
            list.Add(new ListItem("", text));
            list.Add(new ListItem("", tall));
        }

        if (keptEntries) doc.Add(new ListRenderer(list).Unclamped());
        else doc.Add(list);
        using var ms = new MemoryStream();
        doc.Save(ms);
        var bytes = ms.ToArray();
        var placed = ContentStreamReadback.TextPlacements(PdfTestUtil.DecompressAllFlatStreams(bytes))
            .Where(p => p.Text.Length > 1)
            .Select(p => (p.X, p.Y, p.Text))
            .ToList();
        return (placed, Regex.Matches(System.Text.Encoding.Latin1.GetString(bytes), @"/Type\s*/Page\b").Count);
    }

    [Fact]
    public void APathMarkerIsDrawnOnThePieceTheItemBeginsInOnly()
    {
        using var doc = Page();
        var text = new TextStyle { FontRef = Standard14.Helvetica, FontSize = 10 };
        var list = new ListElement(ListStyle.UnorderedSquare) { DefaultStyle = text };
        list.Add(string.Join(' ', Enumerable.Repeat("word", 400)), text).Add("last", text);
        doc.Add(list);
        using var ms = new MemoryStream();
        doc.Save(ms);
        var content = PdfTestUtil.DecompressAllFlatStreams(ms.ToArray());

        Assert.True(Regex.Matches(System.Text.Encoding.Latin1.GetString(ms.ToArray()), @"/Type\s*/Page\b").Count > 1);
        Assert.Equal(2, Regex.Matches(content, @"2\.5 2\.5 re").Count);
    }

    private static Regex Path() => new(@"(?m)( re| c)\r?$");

    private static LayoutDocument Page(bool every = false) => new()
    {
        PageSize = new PdfRectangle(0, 0, 300, 200),
        Margins = new EdgeInsets(20),
        DrawNestedListLevels = every,
    };

    private static ListElement ThreeLevels(ListStyle style, TextStyle text)
    {
        var third = new ListItem("three", text);
        var second = new ListItem("two", text);
        second.AddChild(third);
        var first = new ListItem("one", text);
        first.AddChild(second);
        return new ListElement(style, [first]) { DefaultStyle = text };
    }

    private static string Content(LayoutDocument doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return PdfTestUtil.DecompressAllFlatStreams(ms.ToArray());
    }
}
