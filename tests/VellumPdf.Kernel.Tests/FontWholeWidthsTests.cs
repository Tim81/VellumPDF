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

    // The /W of the font after the text "page", read in the form "c [w1 ... wn]".
    private static Dictionary<int, long> Widths(byte[] font)
    {
        var embedder = new TrueTypeFontEmbedder(font, "F1");
        foreach (var c in "page")
            embedder.GetGlyphId(c);
        embedder.BuildFontFileStream();
        var cidFont = embedder.BuildCidFontDictionary(new PdfIndirectReference(1));
        Assert.Equal(1000, Assert.IsType<PdfInteger>(cidFont.Get(new PdfName("DW"))).Value);

        var w = Assert.IsType<PdfArray>(cidFont.Get(new PdfName("W")));
        var widths = new Dictionary<int, long>();
        for (var i = 0; i < w.Count; i += 2)
        {
            var first = (int)Assert.IsType<PdfInteger>(w[i]).Value;
            var run = Assert.IsType<PdfArray>(w[i + 1]);
            for (var k = 0; k < run.Count; k++)
                widths.Add(first + k, Assert.IsType<PdfInteger>(run[k]).Value);
        }

        return widths;
    }
}
