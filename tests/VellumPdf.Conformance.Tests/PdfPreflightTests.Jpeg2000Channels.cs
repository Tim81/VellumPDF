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

    /// <summary>cdef payload: N(2), then N entries of Cn(2) Typ(2) Asoc(2). Typ 0 is colour, 1 opacity.</summary>
    internal static byte[] Jp2Cdef(params (int Cn, int Typ, int Asoc)[] entries)
        => Jp2CdefDeclaring(entries.Length, entries);

    /// <summary>A cdef payload whose declared entry count is not the number of entries written.</summary>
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

    /// <summary>The same builder the preflight tests use, for the veraPDF parity class in this assembly.</summary>
    internal static byte[] Jp2FileForOracle(
        int nc, int[] depths, byte[]? cdefPayload = null,
        IReadOnlyList<(byte Meth, byte Approx, int? EnumCs)>? colrBoxes = null)
        => BuildJp2(nc, depths[0], depths.Distinct().Count() > 1 ? depths : null, colrBoxes, cdefPayload).File;

    /// <summary>A one-page PDF/A-2b-shaped file drawing the JPX image, with or without /ColorSpace.</summary>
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
        // No cdef box means the codestream holds colour channels only (15444-1 I.5.3.6): two of them.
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
        // The opacity channel is 8 bits, the same as two colour channels; the third colour channel is 16.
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
        // Three components, but only two are colour: opacity does not make it three colour channels.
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
    public void Jpeg2000_CdefNamingAChannelTheCodestreamLacks_ReportsNothingAboutColourChannels()
    {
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
        "two-colr-approx0" => PdfPreflightTests.Jp2FileForOracle(
            3, [8, 8, 8], colrBoxes: [(0x01, 0x00, 16), (0x01, 0x00, 17)]),
        "colr-meth4" => PdfPreflightTests.Jp2FileForOracle(3, [8, 8, 8], colrBoxes: [(0x04, 0x00, null)]),
        "cie-jab" => PdfPreflightTests.Jp2FileForOracle(3, [8, 8, 8], colrBoxes: [(0x01, 0x00, 19)]),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    // The 6.2.8.3 test numbers this library and veraPDF report, as a digit string.
    private static (string Ours, string Vera) Expected(string name, bool withColorSpace) => (name, withColorSpace) switch
    {
        // veraPDF 6.2.8.3-1 counts every channel; the clause counts colour channels, and the cdef box
        // makes one of the two channels opacity.
        ("grey-plus-opacity-cdef", _) => ("", "1"),

        // veraPDF 6.2.8.3-5 compares every channel's depth, so the opacity channel's 4 bits fail it
        // (6.2.8.3-1 fails too, on the two channels); the clause compares the colour channels only.
        ("grey8-plus-opacity4-cdef", _) => ("", "15"),

        // No cdef box: both channels are colour channels. Both sides fail test 1.
        ("two-channels-no-cdef", _) => ("1", "1"),

        // veraPDF 6.2.8.3-5 compares all four channels' depths, so the 16-bit opacity channel fails
        // it; four channels pass test 1 on both sides.
        ("rgb8-plus-opacity16-cdef", _) => ("", "5"),

        // Colour channels of different depths: both sides fail test 5.
        ("rgb-channels-of-different-depths-cdef", _) => ("5", "5"),

        // veraPDF 6.2.8.3-2 does not look at the colr boxes when the image dictionary has a
        // ColorSpace; the clause does not make the APPROX requirement conditional on it.
        ("two-colr-approx0", true) => ("2", ""),
        // Without ColorSpace veraPDF reports test 3 as well for two METH 1 boxes; this library does not:
        // each box's METH is 1, which the clause allows.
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
