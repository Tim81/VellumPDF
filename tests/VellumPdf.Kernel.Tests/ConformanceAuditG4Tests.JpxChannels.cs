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
/// specifications keep the name. ISO 32000-2, 7.4.9, and ISO/IEC 15444-1, I.5.3.6, are the clauses.
/// </summary>
public sealed partial class ConformanceAuditG4Tests
{
    private static byte[] Jp2Of(int channels, int? enumerated, bool palette = false, (int, int)[]? boxes = null,
        bool cmapOnly = false, bool pclrOnly = false) =>
        Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, boxes: boxes, palette: palette, cmapOnly: cmapOnly,
            pclrOnly: pclrOnly);

    // The file with the ihdr channel count rewritten, to build a count the codestream does not have.
    private static byte[] Jp2FileWithIhdrChannels(byte[] jp2, int channels)
    {
        var copy = (byte[])jp2.Clone();
        var at = copy.AsSpan().IndexOf("ihdr"u8);
        copy[at + 4 + 8] = (byte)(channels >> 8);
        copy[at + 4 + 9] = (byte)channels;
        return copy;
    }

    // The file with one more box appended inside its jp2h box, and the length of jp2h adjusted.
    private static byte[] Jp2FileWithRawJp2hBox(byte[] jp2, string type, byte[] payload)
    {
        var at = jp2.AsSpan().IndexOf("jp2h"u8) - 4;
        var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(jp2.AsSpan(at));
        var box = new byte[8 + payload.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        payload.CopyTo(box, 8);
        byte[] bytes = [.. jp2.AsSpan(0, at + length), .. box, .. jp2.AsSpan(at + length)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at), length + box.Length);
        return bytes;
    }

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
    [InlineData(1, 2, 0)] // the 16 profile bytes are no header: the components are not known, so not compared
    [InlineData(3, 2, 0)]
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

    // ── The colour channels must fit the device name ──────────────────────────────────────────

    // ISO/IEC 15444-1, I.5.3.6: a codestream that holds only colour channels in colour order has no cdef box, and any
    // other channel needs one. So with no cdef box every channel is a colour channel.
    [Theory]
    [InlineData(1, 16)] // one channel cannot hold the three components of DeviceRGB
    [InlineData(2, null)] // no colr box: the count chooses DeviceRGB
    [InlineData(2, 16)]
    [InlineData(2, 12)] // a CMYK colr box, but two channels: the name is DeviceRGB, the count chooses
    [InlineData(2, 17)] // greyscale takes one colour channel; the second one would need a cdef box
    [InlineData(3, 17)]
    [InlineData(4, 17)]
    [InlineData(4, 16)]
    [InlineData(5, 16)]
    [InlineData(5, null)]
    [InlineData(5, 12)] // five channels beside a CMYK colr box: no name takes five colour channels
    [InlineData(6, 12)]
    [InlineData(0, 16)] // an ihdr box that gives no channels at all
    [InlineData(0, 17)]
    public void Iso32000_2_7_4_9_AJp2FileWithNoCdefBoxWhoseChannelCountIsNotTheNamesComponentCountIsRefused(int channels,
        int? enumerated)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, Math.Max(channels, 1)), Math.Max(channels, 1), enumerated);
        if (channels == 0)
            jp2 = Jp2FileWithIhdrChannels(jp2, 0);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its ihdr box has {channels} channels and no cdef box, so every one is a colour channel", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        Assert.Throws<InvalidDataException>(() => ImageFile(PdfConformance.None,
            new Kind("jp2", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode")));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWithTwoColourBoxesAndTwoChannelsIsRefused()
    {
        // Two colour boxes and no device space: the count chooses DeviceRGB, which two channels do not reach.
        var jp2 = Jp2Of(2, null, boxes: [(2, 0), (1, 18)]);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
    }

    [Theory]
    [InlineData(1, 17, "DeviceGray")]
    [InlineData(3, 16, "DeviceRGB")]
    [InlineData(4, 12, "DeviceCMYK")]
    [InlineData(4, null, "DeviceCMYK")]
    [InlineData(1, 12, "DeviceGray")] // the name a 2.3.3 save wrote already has one component, so it stays
    [InlineData(3, 12, "DeviceRGB")]
    [InlineData(1, null, "DeviceGray")]
    public void Iso32000_2_7_4_9_AJp2FileWhoseChannelCountIsTheNamesComponentCountKeepsTheName(int channels,
        int? enumerated, string name)
    {
        Assert.Equal(name, ColourSpaceWritten(Jp2Of(channels, enumerated)));
    }

    [Fact]
    public void Iso32000_2_7_4_9_TheMessageForAJp2FileWithNoIhdrBoxNamesTheCodestreamNotTheIhdrBox()
    {
        // A jp2h box with no ihdr box: the count comes from the codestream, so the message cannot say "ihdr box".
        var jp2 = Jp2File(JpxCodestream(16, 16, 2), 2, 16, noIhdr: true);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains("its codestream has 2 channels and no cdef box", e.Message);
        Assert.DoesNotContain("ihdr", e.Message);
        Assert.DoesNotContain("DeviceRgb", e.Message);
        Assert.Contains("DeviceRGB", e.Message);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(6)]
    public void Iso32000_2_7_4_9_TheMessageForAJp2FileWithNoJp2hBoxSaysSo(int channels)
    {
        // The loader writes the colr box itself, so a count with no device space is refused. Five channels would
        // pass a check of the name alone, so only this refusal stops them.
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, null, noJp2h: true);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"no jp2h box has {channels} channels", e.Message);
    }

    // ── A cdef box says which channels are ordinary colour channels ───────────────────────────

    private static (int, int, int)[] Channels(int colour, params int[] otherTypes)
    {
        var l = new List<(int, int, int)>();
        for (var i = 0; i < colour; i++)
            l.Add((i, 0, i + 1));
        for (var i = 0; i < otherTypes.Length; i++)
            l.Add((colour + i, otherTypes[i], 1 + i % Math.Max(colour, 1)));
        return [.. l];
    }

    [Theory]
    [InlineData(5, 16, 3, new[] { 1, 1 }, "DeviceRGB")] // two opacity channels on an RGB image (7.4.9's own example)
    [InlineData(6, 16, 3, new[] { 1, 1, 1 }, "DeviceRGB")]
    [InlineData(5, 16, 3, new[] { 2, 1 }, "DeviceRGB")] // one premultiplied and one plain opacity channel
    [InlineData(4, 16, 3, new[] { 0xFFFF }, "DeviceRGB")] // an unspecified channel is not a colour channel
    [InlineData(2, 17, 1, new[] { 1 }, "DeviceGray")]
    [InlineData(3, 17, 1, new[] { 1, 2 }, "DeviceGray")]
    [InlineData(6, 12, 4, new[] { 1, 1 }, "DeviceCMYK")] // a CMYK colr box and four colour channels: the name follows
    [InlineData(5, 12, 4, new[] { 1 }, "DeviceCMYK")]
    [InlineData(4, 12, 4, new int[0], "DeviceCMYK")]
    [InlineData(5, null, 3, new[] { 1, 1 }, "DeviceRGB")]
    public void Iso32000_2_7_4_9_AJp2FileWhoseCdefBoxMarksAsManyColourChannelsAsTheNameHasIsWritten(int channels,
        int? enumerated, int colour, int[] others, string name)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: Channels(colour, others));
        Assert.Equal(name, ColourSpaceWritten(jp2));
    }

    [Fact]
    public void Iso32000_2_7_4_9_ACmykBoxAmongSeveralLetsFourColourChannelsHaveDeviceCmyk()
    {
        // The last enumerated value is sRGB, which has three components; the CMYK box and four colour channels give
        // the name that fits.
        var jp2 = Jp2File(JpxCodestream(16, 16, 4), 4, 12, extraEnumerated: 16, cdef: Channels(4));
        Assert.Equal("DeviceCMYK", ColourSpaceWritten(jp2));
    }

    [Theory]
    [InlineData(2, 17, 2, new int[0])] // greyscale with two colour channels: 7.4.9 allows one
    [InlineData(3, 16, 1, new[] { 1, 1 })] // an RGB name over one colour channel
    [InlineData(3, 16, 2, new[] { 1 })]
    [InlineData(5, 16, 4, new[] { 1 })] // four colour channels, and no CMYK box to name them
    [InlineData(5, null, 4, new[] { 1 })]
    [InlineData(4, 17, 4, new int[0])]
    [InlineData(3, 16, 0, new[] { 1, 1, 1 })] // no colour channel at all
    [InlineData(3, 16, 0, new[] { 0xFFFF, 0xFFFF, 0xFFFF })] // unspecified entries do not count
    public void Iso32000_2_7_4_9_AJp2FileWhoseCdefBoxMarksColourChannelsNoNameTakesIsRefused(int channels, int? enumerated,
        int colour, int[] others)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: Channels(colour, others));
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its cdef box marks {colour} ordinary colour channels", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AShortCdefBoxIsSkippedAndTheFirstOneLongEnoughIsRead()
    {
        // A box whose payload cannot hold its own entry count is skipped, so with no other cdef box the file is judged
        // as one with none: five channels are five colour channels, which DeviceRGB does not take, and the message
        // says the loader could not read a cdef box, not that there is none. The first box long enough is the one
        // read, and with two of those the first decides.
        var codestream = JpxCodestream(16, 16, 5);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2File(codestream, 5, 16, cdef: Channels(3, 1, 1))));
        var shortCount = Jp2FileWithRawJp2hBox(Jp2File(codestream, 5, 16), "cdef", [0, 9, 0, 0, 0, 0, 0, 1]);
        Assert.Contains("and no cdef box the loader can read, so every one",
            Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(shortCount)).Message);
        var onlyTheCount = Jp2FileWithRawJp2hBox(Jp2File(codestream, 5, 16), "cdef", [0]);
        Assert.Contains("and no cdef box the loader can read, so every one",
            Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(onlyTheCount)).Message);
        // A short box first and a valid one after it: the valid one is read (three colour channels, two opacity).
        byte[] valid = [0, 5, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 2, 0, 2, 0, 0, 0, 3, 0, 3, 0, 1, 0, 1, 0, 4, 0, 1, 0, 2];
        var shortThenValid = Jp2FileWithRawJp2hBox(shortCount, "cdef", valid);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(shortThenValid));
        // The first box marks one colour channel, the appended one three: the first decides, so the file is refused.
        var twice = Jp2FileWithRawJp2hBox(Jp2File(codestream, 5, 16, cdef: Channels(1, 1, 1, 1, 1)), "cdef",
            [0, 3, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 2, 0, 2, 0, 0, 0, 3]);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(twice));
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJp2FileWithOpacityChannelsBeyondItsColourChannelsIsNotReported()
    {
        // Five channels, three of them colour: 6.2.8.3 counts the colour channels, so nothing is reported under a PDF/A
        // claim. veraPDF 1.30.4 counts the ihdr channels and fails the file; the text does not.
        var jp2 = Jp2File(JpxCodestream(16, 16, 5), 5, 16, cdef: Channels(3, 1, 1));
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-cdef", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        var file = Save(doc);
        Assert.Equal("DeviceRGB", Written(file).Name("ColorSpace"));
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Equal(["6.2.8.3-1"], VeraFailures("2b", file));
    }

    // ── A palette ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWithAPaletteKeepsTheNameWhateverItsChannelCount()
    {
        // The pclr box turns one stored channel into the colour channels of the palette's colour space; the loader
        // does not read it, so the ihdr count says nothing about the colour channels.
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2Of(1, 16, palette: true)));
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2Of(1, 16, pclrOnly: true)));
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2File(JpxCodestream(16, 16, 1), 1, 16, palette: true,
            cdef: Channels(3))));
    }

    [Fact]
    public void Iso32000_2_7_4_9_ACmapBoxWithoutAPclrBoxInAJp2FileIsNotAPaletteAndIsJudgedByItsChannelCount()
    {
        // ISO/IEC 15444-1, I.5.3.4, forbids a cmap box without a pclr box in a JP2 file, so such a file is not a
        // palette and is judged by its ihdr channel count: one or two channels beside sRGB lack a colour channel, and
        // the message says what is wrong with the file; three are fine.
        foreach (var channels in new[] { 1, 2 })
        {
            var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2Of(channels, 16, cmapOnly: true)));
            Assert.Contains("a cmap box and no pclr box", e.Message);
        }
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2Of(3, 16, cmapOnly: true)));
    }

    // The file with its ftyp brand and compatibility entry replaced (same length), so it names the JPX brand.
    private static byte[] Jp2WithBrand(byte[] jp2, string brand, string compatible)
    {
        var copy = (byte[])jp2.Clone();
        var at = copy.AsSpan().IndexOf("ftyp"u8) + 4;
        System.Text.Encoding.ASCII.GetBytes(brand).CopyTo(copy, at);
        System.Text.Encoding.ASCII.GetBytes(compatible).CopyTo(copy, at + 8);
        return copy;
    }

    [Theory]
    [InlineData("jpx ", "jpx ")]
    [InlineData("jp2 ", "jpx ")] // a JP2 brand that lists JPX as compatible is a JPX file
    [InlineData("jp2 ", "jpxb")] // the JPX baseline compatibility brand
    [InlineData("jpxb", "jp2 ")]
    public void Iso32000_2_7_4_9_ACmapBoxWithoutAPclrBoxInAJpxFileKeepsTheNameAndItsDepthsAreNotCompared(string brand,
        string compatible)
    {
        // ISO/IEC 15444-2:2004, M.5.1.2, numbers the channels of a JPX file by the cmap entries, and no sentence of
        // M.11.5 or M.11.6 ties the box to a palette, so the ihdr count says nothing about the colour channels. The
        // four files are the ones a JP2 brand refuses; the name is the one a 2.3.3 save wrote.
        foreach (var (channels, enumerated, name) in new[] { (4, 16, "DeviceRGB"), (3, 17, "DeviceGray"), (1, 16, "DeviceRGB") })
        {
            var jp2 = Jp2WithBrand(Jp2Of(channels, enumerated, cmapOnly: true), brand, compatible);
            Assert.Equal(name, ColourSpaceWritten(jp2));
        }
        var depths = Jp2WithBrand(Jp2File(JpxCodestream(16, 16, 3), 3, 16, [7, 7, 3], cmapOnly: true), brand, compatible);
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jpx-cmap", depths, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Save(doc);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
    }

    // ── Which lone colr boxes lose the name ──────────────────────────────────────────────────

    [Theory]
    [InlineData(1, 4, 0)] // a lone vendor colour box (method 4)
    [InlineData(3, 4, 0)]
    [InlineData(3, 7, 0)] // a method the loader does not read
    public void Iso32000_2_7_4_9_ALoneColourBoxThatIsNotAnIccProfileOrAnEnumeratedSpaceKeepsTheName(int channels, int method,
        int value)
    {
        var jp2 = Jp2Of(channels, null, boxes: [(method, value)]);
        Assert.Equal(channels == 1 ? "DeviceGray" : "DeviceRGB", ColourSpaceWritten(jp2));
    }

    [Theory]
    [InlineData(new byte[] { 1, 0 })] // under 3 bytes
    [InlineData(new byte[] { 1, 0, 0, 0, 0 })] // method 1 with an enumerated value cut short
    [InlineData(new byte[] { 9, 0, 0 })] // a method the loader does not read
    public void Iso32000_2_7_4_9_AMalformedLoneColourBoxKeepsTheName(byte[] payload)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [payload]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(jp2));
    }

    // ── The report quotes no caller text (M4) and covers a band logo (L1) ────────────────────

    [Fact]
    public void Iso19005_2_6_2_8_3_TheReportOfAJpxImageQuotesNoAlternativeText()
    {
        var alt = "line one\nline two " + new string('x', 300);
        using var doc = DocumentWith(PdfConformance.PdfA2b, ApproxKind(), alt);
        Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.DoesNotContain("line one", item.Message);
        Assert.DoesNotContain("xxxx", item.Message);
        Assert.DoesNotContain('\n', item.Message);
        Assert.Equal("The JPEG 2000 image of 16 by 16 pixels has more than one colour specification and not exactly " +
            "one of them has an APPROX of 1; PDF/A-2 requires exactly one. The image is written as it is.", item.Message);
        Assert.Equal(LayoutElementKind.Image, item.ElementKind);
        Assert.Equal(0, item.ElementIndex);
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJpxImageInARunningBandLogoIsReportedInTheBandOnEveryPage()
    {
        using var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Header = new RunningBand(BandZone.Logo(new LayoutImage(Load(ApproxKind())) { AltText = "logo text" }),
            BandZone.Empty, BandZone.Empty);
        for (var i = 0; i < 3; i++)
            doc.Add(new LayoutImage(Load(new Kind("jpeg", Jpeg(4, 2, 3), 4, 2, "DeviceRGB", 8, "DCTDecode"))) { BreakBefore = VellumPdf.Layout.Core.PageBreakMode.Page });
        Save(doc);
        var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Equal(LayoutElementKind.Header, item.ElementKind);
        Assert.Equal(3, item.Count);
        Assert.DoesNotContain("logo text", item.Message);
    }

    // ── Colour channels only, and depth only ─────────────────────────────────────────────────

    [Fact]
    public void Iso19005_2_6_2_8_3_ABpccBoxOfOneDepthAndDifferentSignsIsNotReported()
    {
        // 07 87 07: three channels of 8 bits, the second one signed. The sign is not part of the bit depth (ISO/IEC
        // 15444-1, Table A.11), and 6.2.8.3 compares the bit depth. veraPDF 1.30.4 fails the file on 6.2.8.3-5.
        var kind = new Kind("jp2-sign", Jp2File(JpxCodestream(16, 16, 3), 3, 16, [7, 0x87, 7]), 16, 16, "DeviceRGB", 8,
            "JPXDecode");
        using var doc = DocumentWith(PdfConformance.PdfA2b, kind);
        var file = Save(doc);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Equal(["6.2.8.3-5"], VeraFailures("2b", file));
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_ADifferentDepthOnAnOpacityChannelIsNotReportedButOnAColourChannelIs()
    {
        // Four channels, bpcc 8, 8, 8 and 4 bits. The cdef box makes the fourth an opacity channel, which 6.2.8.3 does
        // not cover; with no cdef box it is a colour channel (a CMYK file) and the depths differ.
        var withOpacity = new Kind("jp2-op", Jp2File(JpxCodestream(16, 16, 4), 4, 16, [7, 7, 7, 3], cdef: Channels(3, 1)),
            16, 16, "DeviceRGB", 8, "JPXDecode");
        using var a = DocumentWith(PdfConformance.PdfA2b, withOpacity);
        Save(a);
        Assert.DoesNotContain(a.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);

        var colour = new Kind("jp2-cmyk", Jp2File(JpxCodestream(16, 16, 4), 4, 12, [7, 7, 7, 3]), 16, 16, "DeviceCMYK", 8,
            "JPXDecode");
        using var b = DocumentWith(PdfConformance.PdfA2b, colour);
        Save(b);
        Assert.Contains("colour channels of different bit depths",
            Assert.Single(b.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA).Message);
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AFileWithAPaletteHasNoDepthsComparedBecauseItsColourChannelsAreNotRead()
    {
        var kind = new Kind("jp2-pal", Jp2File(JpxCodestream(16, 16, 1), 1, 16, [7, 3], palette: true), 16, 16, "DeviceRGB", 8,
            "JPXDecode");
        using var doc = DocumentWith(PdfConformance.PdfA2b, kind);
        Save(doc);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_TwoColourBoxesWithExactlyOneApproxOfOneAreNotReportedAndTwoApproxOfOneAre()
    {
        // colr payloads: METH, PREC, APPROX, then the enumerated value (METH 1) or a profile (METH 2).
        byte[] approxOne = [1, 0, 1, 0, 0, 0, 16];
        byte[] approxZero = [1, 0, 0, 0, 0, 0, 18];
        byte[] icc = [2, 0, 1, .. new byte[16]];
        foreach (var (boxes, reported) in new[]
        {
            (new[] { approxOne, approxZero }, false), (new[] { approxZero, approxOne }, false),
            (new[] { approxOne, approxOne }, true), (new[] { approxZero, approxZero }, true),
            (new[] { approxOne, icc }, true), (new[] { approxOne }, false),
        })
        {
            var kind = new Kind("jp2-approx", Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: boxes), 16, 16, "DeviceRGB",
                8, "JPXDecode");
            using var doc = DocumentWith(PdfConformance.PdfA2b, kind);
            Save(doc);
            Assert.Equal(reported, doc.Diagnostics.Any(d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA));
        }
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_ATwoColourBoxFileIsReportedWhetherOrNotColorSpaceIsWrittenAndPassesVeraPdfWithIt()
    {
        // The clause is not conditioned on the dictionary lacking ColorSpace. veraPDF 1.30.4 checks APPROX only
        // without one, so it passes this file, which writes DeviceRGB.
        using var doc = DocumentWith(PdfConformance.PdfA2b, ApproxKind());
        var file = Save(doc);
        Assert.Equal("DeviceRGB", Written(file).Name("ColorSpace"));
        Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        Assert.Empty(VeraFailures("2b", file));
    }

    // ── A lone colr box that names no device space: the colour channels must have its components ─────────

    // A colr payload of METH 2 whose profile is a 128-byte header with the given data colour space (ICC.1, 7.2.6).
    private static byte[] IccColr(string colourSpace) =>
        [2, 0, 0, .. new byte[16], .. System.Text.Encoding.ASCII.GetBytes(colourSpace), .. new byte[108]];

    private static byte[] Jp2WithColr(int channels, byte[] colr, (int, int, int)[]? cdef = null) =>
        Jp2File(JpxCodestream(16, 16, channels), channels, null, rawColr: [colr], cdef: cdef);

    // The enumerated-space counts follow ISO/IEC 15444-2:2004, Table M.25 (see the loader); 18 is sYCC.
    [Theory]
    [InlineData(3, 18)]
    [InlineData(3, 20)] // e-sRGB
    [InlineData(3, 21)] // ROMM-RGB
    [InlineData(3, 24)] // e-sYCC
    [InlineData(3, 14)] // CIELab, "the three components"
    [InlineData(1, 0)] // bi-level
    [InlineData(4, 13)] // YCCK
    public void Iso32000_2_7_4_9_AFileWithOneEnumeratedColourBoxWhoseComponentsTheColourChannelsHaveHasNoColorSpace(int channels,
        int enumerated)
    {
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-enum", Jp2File(JpxCodestream(16, 16, channels), channels,
            null, boxes: [(1, enumerated)]), 16, 16, "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
    }

    [Theory]
    [InlineData(1, 18)] // sYCC takes three colour channels
    [InlineData(2, 18)]
    [InlineData(4, 18)]
    [InlineData(5, 18)]
    [InlineData(2, 20)]
    [InlineData(4, 21)]
    [InlineData(1, 14)]
    [InlineData(3, 0)] // bi-level takes one
    [InlineData(3, 13)] // YCCK takes four
    public void Iso32000_2_7_4_9_AFileWithOneEnumeratedColourBoxWhoseComponentsTheColourChannelsLackIsRefused(int channels,
        int enumerated)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, null, boxes: [(1, enumerated)]);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its ihdr box has {channels} channels and no cdef box, so every one is a colour channel", e.Message);
        Assert.Contains($"only colour specification is enumerated colour space {enumerated}", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
    }

    [Theory]
    [InlineData("RGB ", 3)]
    [InlineData("GRAY", 1)]
    [InlineData("CMYK", 4)]
    [InlineData("Lab ", 3)]
    [InlineData("2CLR", 2)]
    [InlineData("5CLR", 5)]
    [InlineData("ACLR", 10)]
    public void Iso32000_2_7_4_9_AFileWithOneIccProfileWhoseColourSpaceTheColourChannelsFitHasNoColorSpace(string space,
        int channels)
    {
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-icc", Jp2WithColr(channels, IccColr(space)), 16, 16,
            "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
    }

    [Theory]
    [InlineData("RGB ", 1)]
    [InlineData("RGB ", 2)]
    [InlineData("RGB ", 4)]
    [InlineData("RGB ", 5)]
    [InlineData("GRAY", 2)]
    [InlineData("GRAY", 3)]
    [InlineData("CMYK", 3)]
    [InlineData("2CLR", 3)]
    [InlineData("5CLR", 4)]
    public void Iso32000_2_7_4_9_AFileWithOneIccProfileWhoseColourSpaceTheColourChannelsDoNotFitIsRefused(string space,
        int channels)
    {
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2WithColr(channels, IccColr(space))));
        Assert.Contains("its only colour specification is an ICC profile of", e.Message);
        Assert.Contains($"its ihdr box has {channels} channels", e.Message);
    }

    [Fact]
    public void Iso32000_2_7_4_9_TheColourChannelsOfAFileWithNoColorSpaceAreCountedByTheCdefBox()
    {
        // Five channels, an RGB profile, three colour and two opacity channels: fits. The same profile over a cdef box
        // that marks two colour channels does not, and a grey profile with one colour and one opacity channel fits.
        byte[] icc = IccColr("RGB ");
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-icc-cdef", Jp2WithColr(5, icc, Channels(3, 1, 1)), 16, 16,
            "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-grey-icc-cdef", Jp2WithColr(2, IccColr("GRAY"),
            Channels(1, 1)), 16, 16, "DeviceGray", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2WithColr(4, icc, Channels(2, 1, 1))));
        Assert.Contains("its cdef box marks 2 ordinary colour channels", e.Message);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2WithColr(3, [1, 0, 0, 0, 0, 0, 18], Channels(2, 1))));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AColourSpaceWhoseComponentsAreNotKnownIsNotComparedAndAProfileWithNoHeaderEither()
    {
        // Enumerated value 99 is reserved and has no count, a profile signature outside Table 19 has none, and a
        // profile cut short before byte 20 has no header to read. The loader keeps main's bytes for all three.
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-99", Jp2File(JpxCodestream(16, 16, 2), 2, null,
            boxes: [(1, 99)]), 16, 16, "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-xxxx", Jp2WithColr(2, IccColr("XXXX")), 16, 16,
            "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-short", Jp2WithColr(2, [2, 0, 0, .. new byte[16]]), 16,
            16, "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AFileWrittenWithNoColorSpaceAndTwoOrFiveColourChannelsIsReportedAndOneOfThreeIsNot()
    {
        // 6.2.8.3 allows 1, 3 or 4 colour channels. A device name already has one of those counts, so only a file
        // written with no ColorSpace can have another: a two-channel profile fits its own count and is reported.
        foreach (var (space, channels, reported) in new[] { ("2CLR", 2, true), ("5CLR", 5, true), ("RGB ", 3, false),
            ("GRAY", 1, false), ("CMYK", 4, false) })
        {
            using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-count", Jp2WithColr(channels, IccColr(space)), 16, 16,
                "DeviceRGB", 8, "JPXDecode"));
            Save(doc);
            var items = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA).ToArray();
            Assert.Equal(reported, items.Length == 1);
            if (reported)
                Assert.Contains("a number of colour channels other than 1, 3 or 4", items[0].Message);
        }

        // The cdef box decides what is counted: three colour channels beside two opacity channels is fine.
        using var withOpacity = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-count-cdef", Jp2WithColr(5, IccColr("RGB "),
            Channels(3, 1, 1)), 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Save(withOpacity);
        Assert.DoesNotContain(withOpacity.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
    }

    // ── A cdef box that names a channel twice or one the image does not have ──────────────────

    [Theory]
    [InlineData(3, 16, new[] { 0, 1, 2, 2 }, "DeviceRGB")] // channel 2 twice
    [InlineData(1, 17, new[] { 0, 0 }, "DeviceGray")]
    [InlineData(3, 12, new[] { 0, 1, 2, 2 }, "DeviceRGB")] // three distinct, a CMYK box: not four
    [InlineData(1, 12, new[] { 0, 1, 2, 3 }, "DeviceGray")] // three channels the image lacks: one distinct, not four
    [InlineData(3, 16, new[] { 0, 1, 2, 7 }, "DeviceRGB")] // a fourth entry for a channel the image lacks
    public void Iso32000_2_7_4_9_ACdefBoxCountsDistinctColourChannelsBelowTheChannelCount(int channels, int enumerated,
        int[] colourEntries, string name)
    {
        // ISO/IEC 15444-1, I.5.3.6, does not allow one (Typ, Asoc) pair twice, and says nothing that bounds Cn; the
        // loader counts distinct channels below the channel count, so no name is written whose components differ.
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        Assert.Equal(name, ColourSpaceWritten(Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef)));
    }

    [Theory]
    [InlineData(3, 16, new[] { 0, 1, 9 }, 2)] // channel 9 does not exist
    [InlineData(1, 16, new[] { 0, 1, 2 }, 1)] // two of three colour channels do not exist
    [InlineData(4, 12, new[] { 0, 1, 2, 2 }, 3)] // channel 2 twice leaves three, not the four CMYK has
    [InlineData(3, 18, new[] { 0, 1, 9 }, 2)] // the lone-sYCC path counts the same way
    public void Iso32000_2_7_4_9_ACdefBoxWhoseDistinctColourChannelsBelowTheChannelCountAreTooFewIsRefused(int channels,
        int enumerated, int[] colourEntries, int distinct)
    {
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its cdef box marks {distinct} ordinary colour channels", e.Message);
    }

    // ── A jplh box is not carried into the file, so the message says the channels may be defined there ──────

    [Fact]
    public void Iso32000_2_7_4_9_TheMessageForAJpxFileWithACompositingLayerHeaderSaysItIsNotWrittenWithTheFile()
    {
        // Four channels, sRGB, no cdef box in the jp2h box: a jplh box could give the fourth an opacity role (ISO/IEC
        // 15444-2:2004, M.11.7), but the loader writes no jplh box, so the file it writes has four colour channels.
        var plain = Jp2File(JpxCodestream(16, 16, 4), 4, 16);
        var at = plain.AsSpan().IndexOf("jp2c"u8) - 4;
        byte[] jplh = [0, 0, 0, 8, .. "jplh"u8];
        var jpx = Jp2WithBrand([.. plain.AsSpan(0, at), .. jplh, .. plain.AsSpan(at)], "jpx ", "jpx ");
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jpx));
        Assert.Contains("and no cdef box in its jp2h box, and the jplh box, which may define them, is not written with the file",
            e.Message);
        // Without the jplh box the message is the plain one, and it does not mention the box.
        var without = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(plain));
        Assert.DoesNotContain("jplh", without.Message);
    }

    // ── Depths: the range 1 to 38, and the codestream's own depths where the loader reads the dimensions from it ─

    [Fact]
    public void Iso19005_2_6_2_8_3_AColourChannelOfMoreThanThirtyEightBitsIsReported()
    {
        // ISO 19005-2, 6.2.8.3, allows a bit depth of 1 to 38 (ISO/IEC 15444-1, Table I.6 gives the field 7 bits and
        // a value of one less). 38 bits passes; 39 does not, from a bpcc box, an ihdr box, or the codestream.
        foreach (var (depths, reported) in new[] { (38, false), (39, true), (49, true) })
        {
            var bpcc = Jp2File(JpxCodestream(16, 16, 3), 3, 16, [(byte)(depths - 1), (byte)(depths - 1), (byte)(depths - 1)]);
            var ihdr = Jp2File(JpxCodestream(16, 16, 3, depths - 1), 3, 16);
            ihdr[ihdr.AsSpan().IndexOf("ihdr"u8) + 4 + 8 + 2] = (byte)(depths - 1);
            var bare = JpxCodestream(16, 16, 3, depths - 1);
            var noJp2h = Jp2File(JpxCodestream(16, 16, 1, depths - 1), 1, null, noJp2h: true);
            foreach (var bytes in new[] { bpcc, ihdr, bare, noJp2h })
            {
                using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-depth", bytes, 16, 16, "DeviceRGB", 8, "JPXDecode"));
                Save(doc);
                var items = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA).ToArray();
                Assert.Equal(reported, items.Length == 1);
                if (reported)
                    Assert.Contains("a colour channel whose bit depth is outside 1 to 38", items[0].Message);
            }
        }
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AnOpacityChannelOfMoreThanThirtyEightBitsIsNotReported()
    {
        // bpcc 8, 8, 8 and 49 bits, with a cdef box that makes the fourth an opacity channel: 6.2.8.3 covers colour
        // channels only.
        var jp2 = Jp2File(JpxCodestream(16, 16, 4), 4, 16, [7, 7, 7, 0x30], cdef: Channels(3, 1));
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-op49", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Save(doc);
        Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
    }

    [Theory]
    [InlineData(false)] // a bare codestream
    [InlineData(true)] // a JP2 file with no jp2h box
    public void Iso19005_2_6_2_8_3_ColourChannelsOfDifferentDepthsOnlyTheCodestreamShowsAreReported(bool jp2)
    {
        // The loader synthesises an ihdr box with the first component's depth and no bpcc box (ISO/IEC 15444-1,
        // I.5.3.1, wants BPC 255 and a bpcc box when the depths differ), so the embedded JP2 contradicts its
        // codestream. The bytes are written as they have been; the Layout save reports the difference.
        var codestream = JpxCodestream(16, 16, 3, depths: [8, 8, 16]);
        var bytes = jp2 ? Jp2File(codestream, 3, null, noJp2h: true) : codestream;
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jpx-mixed", bytes, 16, 16, "DeviceRGB", null, "JPXDecode"));
        Save(doc);
        Assert.Contains("colour channels of different bit depths",
            Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA).Message);
        // The same depths with equal Ssiz are not a difference.
        var same = JpxCodestream(16, 16, 3, depths: [16, 16, 16]);
        using var ok = DocumentWith(PdfConformance.PdfA2b, new Kind("jpx-same", same, 16, 16, "DeviceRGB", 16, "JPXDecode"));
        Save(ok);
        Assert.DoesNotContain(ok.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
    }

    // ── A colr method of 4 (a vendor box) with a name is reported (the METH rule has more than one value to cover) ──

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void Iso19005_2_6_2_8_3_AColourSpecificationOfMethodFourOrSevenIsReported(int method)
    {
        // METH 4 is a vendor colour specification, which 6.2.8.3 does not allow; so is any other value outside 1 to 3.
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(method, 0)]);
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-meth", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Save(doc);
        Assert.Contains("method is not 1, 2 or 3",
            Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA).Message);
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
