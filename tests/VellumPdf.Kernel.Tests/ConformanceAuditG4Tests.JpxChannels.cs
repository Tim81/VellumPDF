// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Elements;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG4Support;
using LayoutDiagnosticCode = VellumPdf.Layout.LayoutDiagnosticCode;
using LayoutElementKind = VellumPdf.Layout.LayoutElementKind;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// JPEG 2000 files with a jp2h box: which device name is written for which channel count, and which colour
/// specifications keep the name. ISO 32000-2, 7.4.9, is the clause; ISO/IEC 15444 is not held.
/// </summary>
public sealed partial class ConformanceAuditG4Tests
{
    private static byte[] Jp2Of(int channels, int? enumerated, bool palette = false, (int, int)[]? boxes = null) =>
        Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, boxes: boxes, palette: palette);

    private static string? ColourSpaceWritten(byte[] jp2, PdfConformance claim = PdfConformance.None)
    {
        var kind = new Kind("jp2", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode");
        return Written(ImageFile(claim, kind)).Name("ColorSpace");
    }

    // ── Two or more colr boxes and none a device space keep the device name (M1) ───────────────

    public static TheoryData<int, int, int, int, int> TwoColourBoxesWithNoDeviceSpace() => new()
    {
        { 3, 2, 0, 1, 18 }, // ICC profile, then sYCC
        { 3, 4, 0, 1, 18 }, // vendor colour, then sYCC
        { 3, 1, 19, 2, 0 }, // CIEJab, then an ICC profile
        { 3, 1, 19, 1, 18 }, // CIEJab, then sYCC
        { 1, 2, 0, 1, 18 },
        { 1, 4, 0, 1, 18 },
        { 1, 1, 19, 2, 0 },
        { 1, 1, 19, 1, 18 },
    };

    [Theory]
    [MemberData(nameof(TwoColourBoxesWithNoDeviceSpace))]
    public void Iso19005_2_6_2_8_3_AJp2FileWithTwoColourBoxesAndNoDeviceSpaceKeepsItsDeviceNameAndPassesVeraPdf(int channels,
        int method1, int value1, int method2, int value2)
    {
        // veraPDF 1.30.4 accepts an image with a ColorSpace and fails one without it when no colr box has APPROX 1,
        // so the name stays where the file has more than one colr box.
        var jp2 = Jp2Of(channels, null, boxes: [(method1, value1), (method2, value2)]);
        var expected = channels == 1 ? "DeviceGray" : "DeviceRGB";
        Assert.Equal(expected, ColourSpaceWritten(jp2));
        var file = ImageFile(PdfConformance.PdfA2b, new Kind("jp2-two-colr", jp2, 16, 16, expected, 8, "JPXDecode"));
        Assert.Equal(expected, Written(file).Name("ColorSpace"));
        Assert.Empty(VeraFailures("2b", file));
    }

    [Theory]
    [InlineData(1, 2, 0)]
    [InlineData(3, 2, 0)]
    [InlineData(1, 1, 18)]
    [InlineData(3, 1, 18)]
    [InlineData(3, 1, 99)]
    public void Iso19005_2_6_2_8_3_AJp2FileWithOneColourBoxThatIsNotADeviceSpaceHasNoColorSpaceAndPassesVeraPdf(int channels,
        int method, int value)
    {
        var jp2 = Jp2Of(channels, null, boxes: [(method, value)]);
        var file = ImageFile(PdfConformance.PdfA2b, new Kind("jp2-one-colr", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Assert.Null(Written(file).Dict.Get(N("ColorSpace")));
        Assert.Empty(VeraFailures("2b", file));
    }

    // ── The channel count must fit the device name (M2) ───────────────────────────────────────

    [Theory]
    [InlineData(1, 16)] // one channel cannot match the three components of DeviceRGB
    [InlineData(3, 17)] // three channels beside DeviceGray
    [InlineData(2, null)] // no colr box: the count chooses DeviceRGB
    [InlineData(5, null)]
    [InlineData(2, 16)]
    [InlineData(4, 17)]
    [InlineData(6, 12)] // CMYK takes four channels, or five with an opacity channel
    [InlineData(2, 12)]
    public void Iso32000_2_7_4_9_AJp2FileWhoseChannelCountNoDeviceSpaceFitsIsRefused(int channels, int? enumerated)
    {
        // The same data with no jp2h box is refused too, so the file with the box is no more valid than that one.
        var jp2 = Jp2Of(channels, enumerated);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"{channels} channels", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        Assert.Throws<InvalidDataException>(() => ImageFile(PdfConformance.None,
            new Kind("jp2", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode")));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWithTwoColourBoxesAndTwoChannelsIsRefused()
    {
        // Two colour boxes and no device space: the count chooses DeviceRGB, which two channels do not fit.
        var jp2 = Jp2Of(2, null, boxes: [(2, 0), (1, 18)]);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
    }

    [Theory]
    [InlineData(2, 17, "DeviceGray")] // one opacity channel beyond the greyscale space: the ruled case
    [InlineData(4, 16, "DeviceRGB")]
    [InlineData(5, 12, "DeviceCMYK")] // a CMYK colr box names the space where the count fits no other
    [InlineData(4, 12, "DeviceCMYK")]
    [InlineData(1, 12, "DeviceGray")] // the name a 2.3.3 save wrote fits, so it stays
    [InlineData(3, 12, "DeviceRGB")]
    [InlineData(4, null, "DeviceCMYK")]
    public void Iso32000_2_7_4_9_AJp2FileWhoseChannelCountFitsTheDeviceNameIsWritten(int channels, int? enumerated, string name)
    {
        Assert.Equal(name, ColourSpaceWritten(Jp2Of(channels, enumerated)));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWithAPaletteKeepsTheNameWhateverItsChannelCount()
    {
        // The pclr and cmap boxes turn one stored channel into the colour channels of the palette's colour space;
        // the loader does not read them, so the ihdr count says nothing about the colour channels.
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2Of(1, 16, palette: true)));
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJp2FileOfFiveChannelsBesideCmykIsWrittenAndReportedUnderAPdfAClaim()
    {
        // Five channels is one opacity channel beyond CMYK: written as DeviceCMYK, reported as a count of five.
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-5", Jp2Of(5, 12), 16, 16, "DeviceCMYK", 8, "JPXDecode"));
        var file = Save(doc);
        Assert.Equal("DeviceCMYK", Written(file).Name("ColorSpace"));
        var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Contains("has 5 channels", item.Message);
    }

    // ── The report quotes no caller text (M4) and covers a band logo (L1) ────────────────────

    [Fact]
    public void Iso19005_2_6_2_8_3_TheReportOfAJpxImageQuotesNoAlternativeText()
    {
        var alt = "line one\nline two " + new string('x', 300);
        using var doc = DocumentWith(PdfConformance.PdfA2b, TwoChannelKind(), alt);
        Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.DoesNotContain("line one", item.Message);
        Assert.DoesNotContain("xxxx", item.Message);
        Assert.DoesNotContain('\n', item.Message);
        Assert.Equal("The JPEG 2000 image of 16 by 16 pixels has 2 channels; PDF/A-2 allows one, three or four. " +
            "The image is written as it is.", item.Message);
        Assert.Equal(LayoutElementKind.Image, item.ElementKind);
        Assert.Equal(0, item.ElementIndex);
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJpxImageInARunningBandLogoIsReportedInTheBandOnEveryPage()
    {
        using var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Header = new RunningBand(BandZone.Logo(new LayoutImage(Load(TwoChannelKind())) { AltText = "logo text" }),
            BandZone.Empty, BandZone.Empty);
        for (var i = 0; i < 3; i++)
            doc.Add(new LayoutImage(Load(new Kind("jpeg", Jpeg(4, 2, 3), 4, 2, "DeviceRGB", 8, "DCTDecode"))) { BreakBefore = VellumPdf.Layout.Core.PageBreakMode.Page });
        Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Equal(LayoutElementKind.Header, item.ElementKind);
        Assert.Equal(3, item.Count);
        Assert.DoesNotContain("logo text", item.Message);
    }

    // ── A bpcc box that differs only in sign (L4) ───────────────────────────────────────────

    [Fact]
    public void Iso19005_2_6_2_8_3_ABpccBoxOfOneDepthAndDifferentSignsIsReportedAsSuch()
    {
        // 07 87 07: three channels of 8 bits, the second one signed. The whole bpcc byte is compared.
        var kind = new Kind("jp2-sign", Jp2File(JpxCodestream(16, 16, 3), 3, 16, [7, 0x87, 7]), 16, 16, "DeviceRGB", 8,
            "JPXDecode");
        using var doc = DocumentWith(PdfConformance.PdfA2b, kind);
        var file = Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Contains("different bit depths or signs", item.Message);
        Assert.Equal(["6.2.8.3-5"], VeraFailures("2b", file));
    }

    // ── A TIFF whose colour exceeds its alpha (L2) ─────────────────────────────────────────

    [Fact]
    public void Iso32000_1_11_6_5_3_AnAssociatedAlphaTiffWhoseColourExceedsItsAlphaIsWrittenAsItIs()
    {
        // TIFF 6.0 says the colour samples are stored multiplied by alpha, so a colour above its alpha is not a file
        // the format allows. The loader keeps the samples and writes the Matte; it does not repair the data.
        var tiff = Tiff(true, [.. BaseTags(1, 1, 8, 2, 4), Short(338, 1)], [200, 0, 0, 100]);
        var image = Written(ImageFile(PdfConformance.None, new Kind("tiff-over", tiff, 1, 1, "DeviceRGB", 8, "FlateDecode")));
        Assert.Equal("C80000", Convert.ToHexString(image.Decoded));
        Assert.Equal("64", Convert.ToHexString(image.SoftMask!.Decoded));
        Assert.IsType<PdfArray>(image.SoftMask.Dict.Get(N("Matte")));
    }
}
