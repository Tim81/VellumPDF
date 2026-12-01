// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using VellumPdf.Document;

namespace VellumPdf.Conformance.Tests;

// ISO 19005-2 6.2.8.3 counts COLOUR channels (tests 1 and 5), and tests 2 to 4 do not depend on
// the image dictionary's ColorSpace. The channel definition (cdef) box says which channels are
// colour (ISO/IEC 15444-1 I.5.3.6, read on NEN Connect; neither standard is held here).
public sealed partial class PdfPreflightTests
{
    private const string Jp2Rule1 = "ISO19005-2:6.2.8.3-1";
    private const string Jp2Rule2 = "ISO19005-2:6.2.8.3-2";
    private const string Jp2Rule3 = "ISO19005-2:6.2.8.3-3";
    private const string Jp2Rule4 = "ISO19005-2:6.2.8.3-4";
    private const string Jp2Rule5 = "ISO19005-2:6.2.8.3-5";

    /// <summary>
    /// cdef payload: N(2), then N entries of Cn(2) Typ(2) Asoc(2). Typ 0 is colour, 1 opacity.
    /// </summary>
    internal static byte[] Jp2Cdef(params (int Cn, int Typ, int Asoc)[] entries)
        => Jp2CdefDeclaring(entries.Length, entries);

    /// <summary>
    /// A cdef payload whose declared entry count is not the number of entries written.
    /// </summary>
    internal static byte[] Jp2CdefDeclaring(int declared, params (int Cn, int Typ, int Asoc)[] entries)
    {
        var buf = new List<byte>();
        Jp2Append16(buf, (ushort)declared);
        foreach (var (cn, typ, asoc) in entries)
        {
            Jp2Append16(buf, (ushort)cn);
            Jp2Append16(buf, (ushort)typ);
            Jp2Append16(buf, (ushort)asoc);
        }

        return [.. buf];
    }

    /// <summary>
    /// The same builder the preflight tests use, for the veraPDF parity class in this assembly.
    /// </summary>
    internal static byte[] Jp2FileForOracle(
        int nc, int[] depths, byte[]? cdefPayload = null,
        IReadOnlyList<(byte Meth, byte Approx, int? EnumCs)>? colrBoxes = null,
        IReadOnlyList<byte[]>? extraJp2hBoxes = null,
        IReadOnlyList<byte[]>? extraTopLevelBoxes = null)
        => BuildJp2(
            nc, depths[0], depths.Distinct().Count() > 1 ? depths : null, colrBoxes, cdefPayload,
            extraJp2hBoxes, extraTopLevelBoxes).File;

    /// <summary>
    /// A one-page PDF/A-2b-shaped file drawing the JPX image, with or without /ColorSpace.
    /// </summary>
    internal static byte[] JpxPdfForOracle(byte[] jp2, bool withColorSpace)
        => BuildXObjectPdf(
            "/Type /XObject /Subtype /Image /Width 4 /Height 4 /Filter /JPXDecode"
            + (withColorSpace ? " /ColorSpace /DeviceRGB" : string.Empty),
            jp2,
            draw: true);

    private static HashSet<string> Jp2Findings(byte[] jp2, bool withColorSpace = true)
    {
        var result = PdfPreflight.Validate(JpxPdfForOracle(jp2, withColorSpace), PdfConformance.PdfA2B);
        return [.. result.Assertions
            .Where(a => a.RuleId.StartsWith("ISO19005-2:6.2.8.3-", StringComparison.Ordinal))
            .Select(a => a.RuleId)];
    }

    // ── cdef: which channels are colour ───────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_GreyPlusOpacityWithCdef_HasOneColourChannel_NoFinding()
    {
        // Two components, one grey (type 0) and one opacity (type 1): one colour channel.
        var jp2 = BuildJp2(nc: 2, bpc: 8, cdefPayload: Jp2Cdef((0, 0, 1), (1, 1, 0)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_GreyPlusOpacityOfAnotherDepth_NoFinding()
    {
        // Grey 8-bit, opacity 4-bit: the clause asks for one depth over the colour channels only.
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], cdefPayload: Jp2Cdef((0, 0, 1), (1, 1, 0)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_TwoChannelsWithoutCdef_AreTwoColourChannels_Finding1()
    {
        // No cdef box means the codestream holds colour channels only (15444-1 I.5.3.6), so two.
        var jp2 = BuildJp2(nc: 2, bpc: 8);
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_RgbPlusOpacityOf16Bits_WithRgbAt8_NoFinding()
    {
        var jp2 = BuildJp2(nc: 4, bpc: 8, perComponentBpc: [8, 8, 8, 16],
            cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_RgbChannelsOfDifferentDepths_WithCdef_Finding5()
    {
        // The opacity channel is 8 bits, the same as two colour channels; the third colour channel
        // is 16.
        var jp2 = BuildJp2(nc: 4, bpc: 8, perComponentBpc: [8, 8, 16, 8],
            cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0)));
        Assert.Equal([Jp2Rule5], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_ColourChannelsListedOutOfOrder_AreComparedByChannelIndex()
    {
        // Channel 0 is the opacity channel (16 bits); channels 1 to 3 are colour at 8 bits.
        var jp2 = BuildJp2(nc: 4, bpc: 8, perComponentBpc: [16, 8, 8, 8],
            cdefPayload: Jp2Cdef((0, 1, 0), (1, 0, 1), (2, 0, 2), (3, 0, 3)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_FiveColourChannelsWithCdef_Finding1()
    {
        var jp2 = BuildJp2(nc: 5, bpc: 8,
            cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 0, 4), (4, 0, 5)));
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_TwoColourChannelsAndOpacityWithCdef_Finding1()
    {
        // Three components, two colour: opacity does not add a third colour channel.
        var jp2 = BuildJp2(nc: 3, bpc: 8, cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 1, 0)));
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_NoColourChannelAtAll_Finding1()
    {
        // One component of type opacity: zero colour channels is not 1, 3 or 4.
        var jp2 = BuildJp2(nc: 1, bpc: 8, cdefPayload: Jp2Cdef((0, 1, 0)));
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_UnspecifiedChannelType_IsNotColour()
    {
        // Typ 65535 means the channel's use is unspecified; only Typ 0 is colour.
        var jp2 = BuildJp2(nc: 4, bpc: 8, perComponentBpc: [8, 8, 8, 16],
            cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 65535, 65535)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_OpacityDepthOutOfRange_StillFinding5()
    {
        // The range of 1 to 38 is checked on every channel; only uniformity is limited to colour.
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 40], cdefPayload: Jp2Cdef((0, 0, 1), (1, 1, 0)));
        Assert.Equal([Jp2Rule5], Jp2Findings(jp2.File));
    }

    // ── cdef: bounds ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_CdefCountLargerThanTheBox_ReportsNothingAboutColourChannels()
    {
        // Declares 9 entries, holds 1. The set of colour channels is unknown, so neither the count
        // (two components) nor the uniformity (8 against 4) is reported.
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], cdefPayload: Jp2CdefDeclaring(9, (0, 0, 1)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_CdefThatLeavesAChannelUndescribedBesideOneItNamesPastTheLast_IsNotTrusted()
    {
        // Channel 7 is not a channel and is ignored; channel 1 has no description (row D7).
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], cdefPayload: Jp2Cdef((0, 0, 1), (7, 0, 2)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_CdefTooShortForItsCount_StillChecksTheOtherTests()
    {
        // The unreadable cdef costs tests 1 and 5's colour reading only; METH 4 is still reported.
        var jp2 = BuildJp2(nc: 2, bpc: 8, colrBoxes: [(0x04, 0x00, null)], cdefPayload: [0x00]);
        Assert.Equal([Jp2Rule3], Jp2Findings(jp2.File));
    }

    // ── a cdef that fails a row of the table in Jpeg2000Rule is not trusted ──────────────────────
    // Each case below would report something if the box were trusted (a count of colour channels
    // that is not 1, 3 or 4, or a depth difference among them), so an empty result shows it is not.
    // PdfPreflightTests.Jpeg2000Rows.cs has one test for each row; these are the first cases.

    [Fact]
    public void Jpeg2000_CdefWithNoEntries_IsNotTrusted()
    {
        // Read as a list, it would hold zero colour channels.
        var jp2 = BuildJp2(nc: 3, bpc: 8, cdefPayload: Jp2Cdef());
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_CdefCountBelowTheChannelCount_IsNotTrusted()
    {
        // Declares two entries of the three channels; trusted, that is two colour channels.
        var jp2 = BuildJp2(nc: 3, bpc: 8, cdefPayload: Jp2CdefDeclaring(2, (0, 0, 1), (1, 0, 2)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_CdefThatLeavesAChannelUnlisted_IsNotTrusted()
    {
        // Channel 1 is missing from the list; trusted, the two colour channels would be a finding.
        var jp2 = BuildJp2(nc: 3, bpc: 8, cdefPayload: Jp2Cdef((0, 0, 1), (2, 0, 2)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_CdefDescribingChannel0TwiceAndChannel1Never_IsNotTrusted()
    {
        // Channel 1 has no description (row D7). Trusted, that is two colour channels (a finding).
        var jp2 = BuildJp2(nc: 2, bpc: 8, cdefPayload: Jp2Cdef((0, 0, 1), (0, 0, 1)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_CdefListingAChannelAsColourAndOpacity_CountsItOnce_AsColour()
    {
        // Channel 0 is described as both and counts once, as colour; channel 1 is colour. Their
        // depths 8 and 4 differ (and two colour channels are not 3 either: row D4 and D7 are met).
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4],
            cdefPayload: Jp2Cdef((0, 0, 1), (0, 1, 0), (1, 0, 2)));
        Assert.Equal([Jp2Rule1, Jp2Rule5], Jp2Findings(jp2.File).OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void Jpeg2000_CdefWithBytesAfterItsLastEntry_IsNotTrusted()
    {
        // Two colour channels would be a finding if the box were trusted.
        byte[] payload = [.. Jp2Cdef((0, 0, 1), (1, 0, 2)), 0x00, 0x00];
        var jp2 = BuildJp2(nc: 2, bpc: 8, cdefPayload: payload);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_UntrustedCdef_StillChecksTheDepthRangeOnEveryComponent()
    {
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 40], cdefPayload: Jp2Cdef());
        Assert.Equal([Jp2Rule5], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_TwoCdefBoxes_AreNotTrusted_WhicheverComesFirst()
    {
        // One reading of the pair would be two colour channels of depths 8 and 4, the other grey
        // plus opacity. Neither the first nor the last box is taken.
        var greyAndOpacity = Jp2Cdef((0, 0, 1), (1, 1, 0));
        var twoColour = Jp2Cdef((0, 0, 1), (1, 0, 2));
        var first = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], cdefPayload: twoColour,
            extraJp2hBoxes: [Jp2Box("cdef", greyAndOpacity)]);
        var second = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], cdefPayload: greyAndOpacity,
            extraJp2hBoxes: [Jp2Box("cdef", twoColour)]);
        Assert.Empty(Jp2Findings(first.File));
        Assert.Empty(Jp2Findings(second.File));
    }

    [Fact]
    public void Jpeg2000_UnspecifiedChannelAmongFour_IsNotColour()
    {
        // Typ 65535 is not colour, so the colour channels are 0, 1 and 2 and the fourth channel's
        // depth is free.
        var jp2 = BuildJp2(nc: 4, bpc: 8, perComponentBpc: [8, 8, 8, 4],
            cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 65535, 65535)));
        Assert.Empty(Jp2Findings(jp2.File));
    }

    // ── palettes: channels are the entries of the component mapping box ───────────────────────────

    [Fact]
    public void Jpeg2000_PaletteRgbaWithCdef_HasFourChannelsOfOneComponent()
    {
        // One component, four palette columns: the cdef names channels 0 to 3.
        var jp2 = BuildJp2(nc: 1, bpc: 8, cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0)),
            extraJp2hBoxes: [Jp2Pclr(8, 8, 8, 8), Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2), (0, 1, 3))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void Jpeg2000_PaletteOfTwoOrFiveColumnsWithoutCdef_AreThatManyColourChannels_Finding1(int columns)
    {
        var jp2 = BuildJp2(nc: 1, bpc: 8,
            extraJp2hBoxes: [Jp2Pclr([.. Enumerable.Repeat(8, columns)]),
                Jp2Cmap([.. Enumerable.Range(0, columns).Select(c => (0, 1, c))])]);
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_PaletteColumnsOfDifferentDepths_AreColourChannelsOfDifferentDepths_Finding5()
    {
        var jp2 = BuildJp2(nc: 1, bpc: 8,
            extraJp2hBoxes: [Jp2Pclr(8, 8, 4), Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2))]);
        Assert.Equal([Jp2Rule5], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_ComponentDepthsThatThePaletteLevels_AreNotAFinding()
    {
        // Components of 8, 8 and 4 bits, the third read through an 8-bit palette column: the
        // channels are 8, 8 and 8 bits.
        var jp2 = BuildJp2(nc: 3, bpc: 8, perComponentBpc: [8, 8, 4],
            extraJp2hBoxes: [Jp2Pclr(8), Jp2Cmap((0, 0, 0), (1, 0, 0), (2, 1, 0))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_PaletteWithoutItsMappingBoxOrTheOtherWayRound_IsNotTrusted()
    {
        // Two components without a palette would be two colour channels, a finding.
        var paletteOnly = BuildJp2(nc: 2, bpc: 8, extraJp2hBoxes: [Jp2Pclr(8, 8)]);
        var mappingOnly = BuildJp2(nc: 2, bpc: 8, extraJp2hBoxes: [Jp2Cmap((0, 0, 0), (1, 0, 0))]);
        Assert.Empty(Jp2Findings(paletteOnly.File));
        Assert.Empty(Jp2Findings(mappingOnly.File));
    }

    [Fact]
    public void Jpeg2000_ASecondPaletteOrMappingBox_IsNotTrusted()
    {
        // Each file alone would have two colour channels, a finding; the repeated box is ambiguous.
        var map = Jp2Cmap((0, 1, 0), (0, 1, 1));
        var twoPalettes = BuildJp2(nc: 1, bpc: 8, extraJp2hBoxes: [Jp2Pclr(8, 8), Jp2Pclr(8, 8), map]);
        var twoMappings = BuildJp2(nc: 1, bpc: 8, extraJp2hBoxes: [Jp2Pclr(8, 8), map, map]);
        Assert.Empty(Jp2Findings(twoPalettes.File));
        Assert.Empty(Jp2Findings(twoMappings.File));
    }

    [Theory]
    [InlineData(1, 0, 0)] // component 1 of a one-component codestream
    [InlineData(0, 1, 5)] // palette column 5 of two
    [InlineData(0, 2, 0)] // a reserved mapping type
    public void Jpeg2000_MappingEntryThatNamesNothing_IsNotTrusted(int component, int type, int column)
    {
        var jp2 = BuildJp2(nc: 1, bpc: 8,
            extraJp2hBoxes: [Jp2Pclr(8, 8), Jp2Cmap((0, 1, 0), (component, type, column))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    // ── a JPX file's compositing layer header replaces the jp2h channel definition ────────────────

    [Fact]
    public void Jpeg2000_LayerOpacityBox_MakesTheLastChannelOpacity()
    {
        var grey = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], extraTopLevelBoxes: [Jp2Layer(Jp2Opct(0))]);
        var rgb = BuildJp2(nc: 4, bpc: 8, perComponentBpc: [8, 8, 8, 16], extraTopLevelBoxes: [Jp2Layer(Jp2Opct(1))]);
        Assert.Empty(Jp2Findings(grey.File));
        Assert.Empty(Jp2Findings(rgb.File));
    }

    [Fact]
    public void Jpeg2000_LayerOpacityBox_LeavesTwoColourChannelsOfThree_Finding1()
    {
        var jp2 = BuildJp2(nc: 3, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(0))]);
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_LayerChromaKey_LeavesEveryChannelColour()
    {
        // Type 2 carries the channel count and one value per channel.
        var three = BuildJp2(nc: 3, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(2, 3, 0, 0, 0))]);
        var two = BuildJp2(nc: 2, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(2, 2, 0, 0))]);
        Assert.Empty(Jp2Findings(three.File));
        Assert.Equal([Jp2Rule1], Jp2Findings(two.File));
    }

    [Fact]
    public void Jpeg2000_LayerOpacityBox_ReplacesTheJp2hChannelDefinition()
    {
        // The jp2h cdef says both channels are colour (a finding); the layer's Opacity box wins.
        var jp2 = BuildJp2(nc: 2, bpc: 8, cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2)),
            extraTopLevelBoxes: [Jp2Layer(Jp2Opct(0))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_LayerCdef_IsReadAsM117SaysAReaderDoes_ThoughABaselineFileHasNone()
    {
        // ISO/IEC 15444-2 M.9.2.7 says a JPX baseline file has no jp2h box in its layer header, so
        // this file is outside the profile. The rule still reads the layer's definition over the
        // jp2h one, as a reader does (M.11.7).
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 4], cdefPayload: Jp2Cdef((0, 0, 1), (1, 0, 2)),
            extraTopLevelBoxes: [Jp2Layer(Jp2Box("cdef", Jp2Cdef((0, 0, 1), (1, 1, 0))))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_OnlyTheFirstLayerHeaderIsRead()
    {
        // The first layer says grey plus opacity; the second would make both channels colour.
        var jp2 = BuildJp2(nc: 2, bpc: 8,
            extraTopLevelBoxes: [Jp2Layer(Jp2Opct(0)), Jp2Layer(Jp2Box("cdef", Jp2Cdef((0, 0, 1), (1, 0, 2))))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_LayerPremultipliedOpacityBox_LeavesTwoColourChannelsOfThree_Finding1()
    {
        var jp2 = BuildJp2(nc: 3, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(1))]);
        Assert.Equal([Jp2Rule1], Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_LayerWithBothAnOpacityBoxAndACdef_IsNotTrusted()
    {
        // The Opacity box alone would leave two colour channels of three, a finding; the cdef alone
        // would leave three.
        var jp2 = BuildJp2(nc: 3, bpc: 8,
            extraTopLevelBoxes: [Jp2Layer(Jp2Opct(0), Jp2Box("cdef", Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3))))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_LayerOpacityBoxWithFieldsItsTypeDoesNotAllow_IsNotTrusted()
    {
        // Types 0 and 1 carry no channel count or values, so a byte after the type is malformed;
        // type 2 carries a channel count that has to be the layer's (3 channels, 2 named).
        var trailing = BuildJp2(nc: 3, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(0, 5))]);
        var wrongCount = BuildJp2(nc: 2, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(2, 3, 0, 0, 0))]);
        Assert.Empty(Jp2Findings(trailing.File));
        Assert.Empty(Jp2Findings(wrongCount.File));
    }

    [Theory]
    [InlineData(3)] // a reserved type
    [InlineData(0xFF)]
    public void Jpeg2000_LayerOpacityBoxOfAReservedType_IsNotTrusted(int type)
    {
        var jp2 = BuildJp2(nc: 2, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Jp2Opct(type))]);
        Assert.Empty(Jp2Findings(jp2.File));
    }

    [Fact]
    public void Jpeg2000_ChannelsFromSeveralCodestreams_AreNotNumbered()
    {
        // Two components would be two colour channels. A layer header whose codestream registration
        // box names two codestreams takes its channels from both in turn (M.5.1.2), which the rule
        // does not number.
        var registration = BuildJp2(nc: 2, bpc: 8, extraTopLevelBoxes: [Jp2Layer(Creg(0, 1))]);
        Assert.Empty(Jp2Findings(registration.File));
    }

    [Fact]
    public void Jpeg2000_WhenChannelsCannotBeNumbered_TheRangeIsStillCheckedOnEveryComponent()
    {
        var jp2 = BuildJp2(nc: 2, bpc: 8, perComponentBpc: [8, 40], extraTopLevelBoxes: [Jp2Layer(Creg(0, 1))]);
        Assert.Equal([Jp2Rule5], Jp2Findings(jp2.File));
    }

    // Builders for the boxes above. Payload layouts: pclr NE(2) NPC(1) Bi(NPC) then NE entries (one
    // entry of zeros here); cmap CMP(2) MTYP(1) PCOL(1) per channel; opct Otyp(1) [NCH(1) CVi...].

    internal static byte[] Jp2Box(string type, byte[] payload)
        => Jp2MakeBox(
            (uint)((type[0] << 24) | (type[1] << 16) | (type[2] << 8) | type[3]), payload);

    internal static byte[] Jp2Pclr(params int[] depths)
    {
        var payload = new List<byte>();
        Jp2Append16(payload, 1);
        payload.Add((byte)depths.Length);
        foreach (var d in depths)
            payload.Add((byte)((d - 1) & 0x7F));
        foreach (var d in depths)
            payload.AddRange(new byte[(d + 7) / 8]);
        return Jp2Box("pclr", [.. payload]);
    }

    internal static byte[] Jp2Cmap(params (int Component, int Type, int Column)[] entries)
    {
        var payload = new List<byte>();
        foreach (var (component, type, column) in entries)
        {
            Jp2Append16(payload, (ushort)component);
            payload.Add((byte)type);
            payload.Add((byte)column);
        }

        return Jp2Box("cmap", [.. payload]);
    }

    internal static byte[] Jp2Opct(int type, params int[] rest)
        => Jp2Box("opct", [(byte)type, .. rest.Select(r => (byte)r)]);

    internal static byte[] Jp2Layer(params byte[][] children)
        => Jp2Box("jplh", [.. children.SelectMany(c => c)]);

    // ── tests 2 to 4 do not depend on the image dictionary's ColorSpace ───────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Jpeg2000_TwoColrBoxesWithApprox0_Finding2_WithOrWithoutColorSpace(bool withColorSpace)
    {
        var jp2 = BuildJp2(nc: 3, bpc: 8, colrBoxes: [(0x01, 0x00, 16), (0x01, 0x00, 17)]);
        Assert.Equal([Jp2Rule2], Jp2Findings(jp2.File, withColorSpace));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Jpeg2000_ColrMeth4_Finding3_WithOrWithoutColorSpace(bool withColorSpace)
    {
        var jp2 = BuildJp2(nc: 3, bpc: 8, colrBoxes: [(0x04, 0x00, null)]);
        Assert.Equal([Jp2Rule3], Jp2Findings(jp2.File, withColorSpace));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Jpeg2000_CieJab_Finding4_WithOrWithoutColorSpace(bool withColorSpace)
    {
        var jp2 = BuildJp2(nc: 3, bpc: 8, colrBoxes: [(0x01, 0x00, 19)]);
        Assert.Equal([Jp2Rule4], Jp2Findings(jp2.File, withColorSpace));
    }
}

/// <summary>
/// Each case of ISO 19005-2 6.2.8.3 whose verdict differs between this library and veraPDF, and the
/// controls where they agree. The expected sets are the test numbers of 6.2.8.3 each side reports,
/// read from veraPDF's own report. Where they differ, the reason is the clause text (read on NEN
/// Connect, paraphrased): the number of COLOUR channels is limited and their depths must match,
/// which a channel definition box defines; and the APPROX and METH requirements carry no condition
/// on the image dictionary having a ColorSpace entry.
/// </summary>
[Collection("veraPDF")]
public sealed class Jpeg2000VeraPdfParityTests
{
    private static readonly byte[] _greyOpacity = PdfPreflightTests.Jp2Cdef((0, 0, 1), (1, 1, 0));

    private static readonly byte[] _rgbOpacity =
        PdfPreflightTests.Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0));

    public static TheoryData<string, bool> Cases => new()
    {
        { "grey-plus-opacity-cdef", true },
        { "grey8-plus-opacity4-cdef", true },
        { "two-channels-no-cdef", true },
        { "rgb8-plus-opacity16-cdef", true },
        { "rgb-channels-of-different-depths-cdef", true },
        { "two-colour-plus-opacity-cdef", true },
        { "opacity-only-cdef", true },
        { "palette-rgba-cdef", true },
        { "palette-two-columns", true },
        { "layer-opacity-grey", true },
        { "two-colr-approx0", true },
        { "two-colr-approx0", false },
        { "colr-meth4", true },
        { "colr-meth4", false },
        { "cie-jab", true },
        { "cie-jab", false },
    };

    private static byte[] Build(string name) => name switch
    {
        "grey-plus-opacity-cdef" => PdfPreflightTests.Jp2FileForOracle(2, [8, 8], _greyOpacity),
        "grey8-plus-opacity4-cdef" => PdfPreflightTests.Jp2FileForOracle(2, [8, 4], _greyOpacity),
        "two-channels-no-cdef" => PdfPreflightTests.Jp2FileForOracle(2, [8, 8]),
        "rgb8-plus-opacity16-cdef" => PdfPreflightTests.Jp2FileForOracle(4, [8, 8, 8, 16], _rgbOpacity),
        "rgb-channels-of-different-depths-cdef"
            => PdfPreflightTests.Jp2FileForOracle(4, [8, 8, 16, 8], _rgbOpacity),
        "two-colour-plus-opacity-cdef" => PdfPreflightTests.Jp2FileForOracle(
            3, [8, 8, 8], PdfPreflightTests.Jp2Cdef((0, 0, 1), (1, 0, 2), (2, 1, 0))),
        "opacity-only-cdef" => PdfPreflightTests.Jp2FileForOracle(1, [8], PdfPreflightTests.Jp2Cdef((0, 1, 0))),
        "palette-rgba-cdef" => PdfPreflightTests.Jp2FileForOracle(
            1, [8], _rgbOpacity,
            extraJp2hBoxes: [PdfPreflightTests.Jp2Pclr(8, 8, 8, 8),
                PdfPreflightTests.Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2), (0, 1, 3))]),
        "palette-two-columns" => PdfPreflightTests.Jp2FileForOracle(
            1, [8],
            extraJp2hBoxes: [PdfPreflightTests.Jp2Pclr(8, 8), PdfPreflightTests.Jp2Cmap((0, 1, 0), (0, 1, 1))]),
        "layer-opacity-grey" => PdfPreflightTests.Jp2FileForOracle(
            2, [8, 8], extraTopLevelBoxes: [PdfPreflightTests.Jp2Layer(PdfPreflightTests.Jp2Opct(0))]),
        "two-colr-approx0" => PdfPreflightTests.Jp2FileForOracle(
            3, [8, 8, 8], colrBoxes: [(0x01, 0x00, 16), (0x01, 0x00, 17)]),
        "colr-meth4" => PdfPreflightTests.Jp2FileForOracle(3, [8, 8, 8], colrBoxes: [(0x04, 0x00, null)]),
        "cie-jab" => PdfPreflightTests.Jp2FileForOracle(3, [8, 8, 8], colrBoxes: [(0x01, 0x00, 19)]),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    // The 6.2.8.3 test numbers this library and veraPDF report, as a digit string.
    private static (string Ours, string Vera) Expected(string name, bool withColorSpace) => (name, withColorSpace) switch
    {
        // veraPDF 6.2.8.3-1 counts every channel; the clause counts colour channels, and the cdef
        // box makes one of the two channels opacity.
        ("grey-plus-opacity-cdef", _) => ("", "1"),

        // veraPDF 6.2.8.3-5 compares every channel's depth, so the opacity channel's 4 bits fail it
        // (6.2.8.3-1 fails too, on the two channels); the clause compares the colour channels only.
        ("grey8-plus-opacity4-cdef", _) => ("", "15"),

        // No cdef box: both channels are colour channels. Both sides fail test 1.
        ("two-channels-no-cdef", _) => ("1", "1"),

        // veraPDF 6.2.8.3-5 compares all four channels' depths, so the 16-bit opacity channel fails
        // it; four channels pass test 1 on both sides.
        ("rgb8-plus-opacity16-cdef", _) => ("", "5"),

        ("two-colour-plus-opacity-cdef", _) => ("1", ""),
        ("opacity-only-cdef", _) => ("1", ""),
        ("palette-rgba-cdef", _) => ("", ""),
        ("palette-two-columns", _) => ("1", ""),
        ("layer-opacity-grey", _) => ("", "1"),

        // Colour channels of different depths: both sides fail test 5.
        ("rgb-channels-of-different-depths-cdef", _) => ("5", "5"),

        // veraPDF 6.2.8.3-2 does not look at the colr boxes when the image dictionary has a
        // ColorSpace; the clause does not make the APPROX requirement conditional on it.
        ("two-colr-approx0", true) => ("2", ""),
        // Without ColorSpace veraPDF reports test 3 as well for two METH 1 boxes; this library does
        // not: each box's METH is 1, which the clause allows.
        ("two-colr-approx0", false) => ("2", "23"),

        // veraPDF 6.2.8.3-3, same condition.
        ("colr-meth4", true) => ("3", ""),
        ("colr-meth4", false) => ("3", "3"),

        // veraPDF 6.2.8.3-4, same condition.
        ("cie-jab", true) => ("4", ""),
        ("cie-jab", false) => ("4", "4"),

        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Verdicts_AreAsDocumented(string name, bool withColorSpace)
    {
        VeraPdf.EnsureAvailable();

        var pdf = PdfPreflightTests.JpxPdfForOracle(Build(name), withColorSpace);
        var (ours, vera) = Expected(name, withColorSpace);

        var inProcess = PdfPreflight.Validate(pdf, PdfConformance.PdfA2B).Assertions
            .Where(a => a.RuleId.StartsWith("ISO19005-2:6.2.8.3-", StringComparison.Ordinal))
            .Select(a => a.RuleId["ISO19005-2:6.2.8.3-".Length..])
            .Distinct().OrderBy(x => x, StringComparer.Ordinal);

        var baseDir = !OperatingSystem.IsWindows() && Directory.Exists("/tmp") ? "/tmp" : Path.GetTempPath();
        var path = Path.Combine(baseDir, $"vellum-oracle-jpx-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, pdf);
        string report;
        try
        {
            report = VeraPdf.Report(path, "2b");
        }
        finally
        {
            File.Delete(path);
        }

        var veraFailed = Regex.Matches(report, "clause=\"6\\.2\\.8\\.3\" testNumber=\"(\\d+)\" status=\"failed\"")
            .Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x, StringComparer.Ordinal);

        Assert.Equal(ours, string.Concat(inProcess));
        Assert.Equal(vera, string.Concat(veraFailed));
    }
}
