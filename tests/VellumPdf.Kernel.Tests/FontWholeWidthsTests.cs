// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Fonts;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// ISO 32000-1, 9.7.4.3: the widths of /W and /DW are consistent with the font program. A font
/// embedded whole holds every glyph, so /W lists every glyph whose width is not /DW (#906). The
/// expected widths are the advances of the two fonts' hmtx tables in 1/1000.
/// </summary>
public sealed class FontWholeWidthsTests
{
    private static readonly byte[] DejaVu = EmbeddedFontFixtures.Load("DejaVuSans.ttf");
    private static readonly byte[] SourceSans = EmbeddedFontFixtures.Load("SourceSans3-ExtraLight.otf");

    [Fact]
    public void AGlyfFontThatForbidsSubsettingListsTheWidthsOfItsGlyphs()
    {
        var widths = Widths(FontEmbeddingPermissionTests.WithOs2(DejaVu, 3, 0x0100));

        // 6,253 glyphs, 39 of them 1000 wide, none of which the text shows.
        Assert.Equal(6214, widths.Count);
        Assert.Equal(318, widths[3]);   // space, not shown
        Assert.Equal(989, widths[58]);  // W, not shown
        Assert.Equal(278, widths[76]);  // i, not shown
        Assert.Equal(613, widths[68]);  // a, shown
        Assert.Equal(736, widths[6252]);
        Assert.False(widths.ContainsKey(35)); // 1000 wide, so /DW states it
    }

    // A CFF table that does not parse is written as the source file.
    [Fact]
    public void ACffFontWrittenWholeListsTheWidthsOfItsGlyphs()
    {
        var font = EmbeddedFontFixtures.WithTables(
            SourceSans, new Dictionary<string, byte[]> { ["CFF "] = [1, 2, 3] });

        var widths = Widths(font);

        // 2,478 glyphs, 4 of them 1000 wide.
        Assert.Equal(2474, widths.Count);
        Assert.Equal(200, widths[1]);   // space, not shown
        Assert.Equal(764, widths[24]);  // W, not shown
        Assert.Equal(486, widths[28]);  // a, shown
        Assert.Equal(394, widths[2477]);
    }

    // The digits of DejaVu Sans, glyphs 19 to 28, are all 636 wide: "c_first c_last w".
    [Fact]
    public void EqualWidthsOfAWholeFontAreWrittenAsARange()
    {
        var w = WidthsArray(FontEmbeddingPermissionTests.WithOs2(DejaVu, 3, 0x0100));

        var at = Enumerable.Range(0, w.Count - 2).First(i => w[i] is PdfInteger { Value: 19 } && w[i + 1] is PdfInteger);
        Assert.Equal(28, Assert.IsType<PdfInteger>(w[at + 1]).Value);
        Assert.Equal(636, Assert.IsType<PdfInteger>(w[at + 2]).Value);
    }

    // Four is the shortest run of one width written as a range: glyphs 100 to 103 of DejaVu Sans are
    // 636 wide, and glyphs 31 to 33, a run of three between other widths, are 838.
    [Fact]
    public void ARunOfFourEqualWidthsIsARangeAndARunOfThreeIsNot()
    {
        var w = WidthsArray(FontEmbeddingPermissionTests.WithOs2(DejaVu, 3, 0x0100));

        var ranges = new List<(long First, long Last, long Width)>();
        for (var i = 0; i < w.Count;)
        {
            if (w[i + 1] is PdfArray)
            {
                i += 2;
                continue;
            }

            ranges.Add((((PdfInteger)w[i]).Value, ((PdfInteger)w[i + 1]).Value, ((PdfInteger)w[i + 2]).Value));
            i += 3;
        }

        Assert.Contains((100L, 103L, 636L), ranges);
        Assert.DoesNotContain(ranges, r => r.First <= 33 && r.Last >= 31);
    }

    // A CID-keyed CFF table: /W is keyed by CID, which the charset gives, so no width is added until
    // the charset is read (#979).
    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x0100)]
    public void ACidKeyedCffFontListsTheGlyphsShownAndGlyphZero(int fsType)
    {
        var font = EmbeddedFontFixtures.WithTables(
            FontEmbeddingPermissionTests.WithOs2(SourceSans, 3, fsType),
            new Dictionary<string, byte[]> { ["CFF "] = CidKeyedCff() });

        Assert.Equal(
            new Dictionary<int, long> { [0] = 624, [28] = 486, [32] = 478, [34] = 480, [43] = 540 },
            Widths(font));
    }

    // Header, Name INDEX, a Top DICT with ROS and CharStrings, empty String and Global Subr
    // INDEXes, and one charstring, "endchar".
    private static byte[] CidKeyedCff() =>
    [
        1, 0, 4, 1,
        0, 1, 1, 1, 2, (byte)'A',
        0, 1, 1, 1, 10, 139, 139, 139, 12, 30, 28, 0, 28, 17,
        0, 0,
        0, 0,
        0, 1, 1, 1, 2, 14,
    ];

    [Fact]
    public void ASubsetListsTheGlyphsShownAndGlyphZero()
    {
        Assert.Equal(
            new Dictionary<int, long> { [0] = 600, [68] = 613, [72] = 615, [74] = 635, [83] = 635 },
            Widths(DejaVu));
        Assert.Equal(
            new Dictionary<int, long> { [0] = 624, [28] = 486, [32] = 478, [34] = 480, [43] = 540 },
            Widths(SourceSans));
    }

    // The /W of the font after the text "page".
    private static PdfArray WidthsArray(byte[] font)
    {
        var embedder = new TrueTypeFontEmbedder(font, "F1");
        foreach (var c in "page")
            embedder.GetGlyphId(c);
        embedder.BuildFontFileStream();
        var cidFont = embedder.BuildCidFontDictionary(new PdfIndirectReference(1));
        Assert.Equal(1000, Assert.IsType<PdfInteger>(cidFont.Get(new PdfName("DW"))).Value);
        return Assert.IsType<PdfArray>(cidFont.Get(new PdfName("W")));
    }

    // Both forms of 9.7.4.3, "c [w1 ... wn]" and "c_first c_last w", one width for each CID.
    private static Dictionary<int, long> Widths(byte[] font)
    {
        var w = WidthsArray(font);
        var widths = new Dictionary<int, long>();
        var i = 0;
        while (i < w.Count)
        {
            var first = (int)Assert.IsType<PdfInteger>(w[i]).Value;
            if (w[i + 1] is PdfArray run)
            {
                for (var k = 0; k < run.Count; k++)
                    widths.Add(first + k, Assert.IsType<PdfInteger>(run[k]).Value);
                i += 2;
                continue;
            }

            var last = (int)Assert.IsType<PdfInteger>(w[i + 1]).Value;
            var width = Assert.IsType<PdfInteger>(w[i + 2]).Value;
            for (var cid = first; cid <= last; cid++)
                widths.Add(cid, width);
            i += 3;
        }

        return widths;
    }
}
