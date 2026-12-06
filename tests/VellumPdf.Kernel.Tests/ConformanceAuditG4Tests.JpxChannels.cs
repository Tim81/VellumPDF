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

    // The file with the ihdr height and width rewritten, to build an ihdr box that gives no usable dimensions.
    private static byte[] Jp2FileWithIhdrSize(byte[] jp2, int height, int width)
    {
        var copy = (byte[])jp2.Clone();
        var at = copy.AsSpan().IndexOf("ihdr"u8) + 4;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(copy.AsSpan(at), height);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(copy.AsSpan(at + 4), width);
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
    [InlineData(1, 2, 0, "DeviceGray")] // the 16 profile bytes are no header: the profile fails the header check, so the name stays
    [InlineData(3, 2, 0, "DeviceRGB")]
    [InlineData(3, 1, 18, null)]
    [InlineData(3, 1, 21, null)]
    public void Iso19005_2_6_2_8_3_AJp2FileWithOneColourBoxThatIsNotADeviceSpaceHasTheColorSpaceOfItsHeaderAndPassesVeraPdf(
        int channels, int method, int value, string? name)
    {
        var jp2 = Jp2Of(channels, null, boxes: [(method, value)]);
        var file = ImageFile(PdfConformance.PdfA2b, new Kind("jp2-one-colr", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Assert.Equal(name, Written(file).Name("ColorSpace"));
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
        Assert.Contains($"its ihdr box has {Counted(channels, "channel")} and no cdef box, so every one is a colour channel", e.Message);
        AssertNoPluralOfOne(e.Message);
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
        Assert.Contains($"no jp2h box has {Counted(channels, "channel")}", e.Message);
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
        Assert.Contains(
            $"its cdef box marks {Counted(colour, "ordinary colour channel")},", e.Message);
        AssertNoPluralOfOne(e.Message);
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

    // ISO 32000-2, 7.4.9, limits image data to the JPX baseline set except enumerated colour space 19, and ISO/IEC
    // 15444-2:2004, M.9.2.4, asks of it a colour specification from a list that holds no vendor method. A file whose
    // readable colr boxes are none of an ICC profile, an enumerated space of that list other than 19, or CMYK is
    // refused, whatever the channel count and the ColorSpace are.
    [Theory]
    [InlineData(1, 4, 0)] // a lone vendor colour box (method 4)
    [InlineData(3, 4, 0)]
    [InlineData(4, 4, 0)]
    [InlineData(3, 7, 0)] // a method the loader does not read
    [InlineData(1, 0, 0)]
    [InlineData(4, 255, 0)]
    public void Iso32000_2_7_4_9_ALoneVendorOrReservedColourBoxIsRefused(int channels, int method, int value)
    {
        var jp2 = Jp2Of(channels, null, boxes: [(method, value)]);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its only colour specification is a vendor or reserved colour specification (method {method})", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        Assert.Throws<InvalidDataException>(() => ImageFile(PdfConformance.None,
            new Kind("jp2", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode")));
        // A palette does not change that: it says nothing about the colour specification.
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2Of(channels, null, palette: true,
            boxes: [(method, value)])));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AReservedMethodBoxOfThreeBytesIsAColourSpecificationAndIsRefused()
    {
        // A vendor method is read from 4 bytes (METH, PREC, APPROX and one byte of METHDAT); a lone 3-byte METH 9
        // box keeps the device name, as at 2.3.3, and is pinned with the other short boxes below. METH 9 is no
        // allowed method.
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [[9, 0, 0, 0]]);
        Assert.Contains("method 9", Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2)).Message);
    }

    [Theory]
    [InlineData(new byte[] { 1, 0 })] // under 3 bytes: a box with no METH
    [InlineData(new byte[] { 1, 0, 0 })] // METH, PREC and APPROX with no METHDAT
    [InlineData(new byte[] { 9, 0, 0 })] // a vendor method on a box under 4 bytes is not read
    [InlineData(new byte[] { 1, 0, 0, 0, 0 })] // method 1 with an enumerated value cut short: a box, no space
    public void Iso32000_2_7_4_9_AColourBoxTooShortToReadIsNoColourSpecificationOfEitherKindAndKeepsTheName(byte[] payload)
    {
        // The box cannot be told from an allowed one, so a file with only such boxes is not refused for them.
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [payload]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(jp2));
    }

    // A colour specification list as "method:value" pairs in file order.
    private static (int, int)[] ColourBoxList(string boxes) => [.. boxes.Split(',').Select(b =>
        (int.Parse(b.Split(':')[0], System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(b.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture)))];

    [Theory]
    [InlineData("1:1,1:3")] // two reserved values
    [InlineData("1:19,1:19")] // CIEJab twice
    [InlineData("1:19,4:0")] // CIEJab and a vendor box
    [InlineData("4:0,4:0")]
    [InlineData("4:0,1:1")]
    [InlineData("1:22,1:23,1:25")] // values beside the baseline list, none on it
    [InlineData("1:13,7:0")] // 13 and a reserved method
    public void Iso32000_2_7_4_9_AFileWhoseColourBoxesAreNoneOfThemAnAllowedSpaceIsRefusedAtEveryChannelCount(string boxes)
    {
        var colr = ColourBoxList(boxes);
        foreach (var channels in new[] { 1, 3, 4 })
        {
            var jp2 = Jp2Of(channels, null, boxes: colr);
            var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
            Assert.Contains("none of its colour specifications is one that image data may use", e.Message);
            Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
            Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2Of(channels, null, palette: true, boxes: colr)));
        }
    }

    [Theory]
    [InlineData("4:0,2:0", 3)] // a vendor box and an ICC profile
    [InlineData("4:0,3:0", 1)]
    [InlineData("4:0,1:12", 4)] // CMYK is allowed
    [InlineData("1:1,1:16", 3)]
    [InlineData("1:19,1:14", 3)] // CIEJab beside CIELab
    [InlineData("1:19,2:0", 1)]
    [InlineData("1:22,1:24", 3)] // the baseline list ends at 24
    [InlineData("7:0,1:17", 1)]
    public void Iso32000_2_7_4_9_AFileWithOneAllowedColourBoxBesideOthersIsNotRefusedForTheOthers(string boxes, int channels)
    {
        // The channel count is one that the name written has the components for, so only the colour boxes are in question.
        Assert.NotNull(JpxImageLoader.Load(Jp2Of(channels, null, boxes: ColourBoxList(boxes))));
    }

    [Fact]
    public void Iso32000_2_7_4_9_ABoxUnderFourBytesIsASecondBoxThatNamesNoSpaceAndKeepsTheDeviceName()
    {
        // Beside a lone ICC box a box under 4 bytes makes two boxes: the channel count
        // chooses the name, and the report finds more than one colour specification with no APPROX of 1.
        foreach (byte[] shortBox in (byte[][])[[1, 0], [1, 0, 0]])
        {
            foreach (var before in new[] { true, false })
            {
                byte[][] boxes = before ? [shortBox, IccColr("RGB ")] : [IccColr("RGB "), shortBox];
                var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: boxes);
                Assert.Equal("DeviceRGB", ColourSpaceWritten(jp2));
                Assert.Equal(Jp2Findings.ColourSpecificationApprox, JpxImageLoader.Load(jp2).Jp2Findings);
            }
        }

        // Beside enumerated 16 it changes nothing.
        Assert.Equal("DeviceRGB", ColourSpaceWritten(Jp2File(JpxCodestream(16, 16, 3), 3, 16, rawColr: [[1, 0]])));
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_ABoxOfThreeBytesHasItsApproxCounted()
    {
        // A 3-byte box holds METH, PREC and APPROX (ISO/IEC 15444-2:2004, M.11.7.2), so with an APPROX of 1 it is the one
        // box with an APPROX of 1 beside a box of APPROX 0, and the second beside a box of APPROX 1.
        byte[] approx0 = IccColr("RGB ");
        byte[] approx1 = [.. approx0];
        approx1[2] = 1;
        foreach (var before in new[] { true, false })
        {
            foreach (var (shortBox, other, expected) in new[]
            {
                ((byte[])[1, 0, 1], approx0, Jp2Findings.None),
                ((byte[])[1, 0, 0], approx0, Jp2Findings.ColourSpecificationApprox),
                ((byte[])[1, 0, 1], approx1, Jp2Findings.ColourSpecificationApprox),
                ((byte[])[1, 0, 0], approx1, Jp2Findings.None),
            })
            {
                byte[][] boxes = before ? [shortBox, other] : [other, shortBox];
                var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: boxes);
                Assert.Equal(expected, JpxImageLoader.Load(jp2).Jp2Findings);
            }
        }
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_ABoxOfThreeBytesWithAVendorMethodHasItsApproxCounted()
    {
        // The vendor method is read from 4 bytes, but the APPROX of a 3-byte box counts whatever its METH
        // (ISO/IEC 15444-2:2004, M.11.7.2, Figure M.16), as for a METH 1 box.
        byte[] approx0 = IccColr("RGB ");
        byte[] approx1 = [.. approx0];
        approx1[2] = 1;
        foreach (var before in new[] { true, false })
        {
            foreach (var (shortBox, other, expected) in new[]
            {
                ((byte[])[9, 0, 1], approx0, Jp2Findings.None),
                ((byte[])[9, 0, 0], approx0, Jp2Findings.ColourSpecificationApprox),
                ((byte[])[9, 0, 1], approx1, Jp2Findings.ColourSpecificationApprox),
                ((byte[])[9, 0, 0], approx1, Jp2Findings.None),
            })
            {
                byte[][] boxes = before ? [shortBox, other] : [other, shortBox];
                var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: boxes);
                Assert.Equal(expected, JpxImageLoader.Load(jp2).Jp2Findings);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Iso32000_2_7_4_9_ABoxOfThreeBytesWithAnAllowedMethodIsAnAllowedColourSpecification(int method)
    {
        // A vendor box, or CIEJab, beside a 3-byte box of METH 1, 2 or 3 is saved, as at 2.3.3: the short box holds a
        // METH, which makes it an allowed colour specification, though it names no space. Its APPROX does not matter.
        foreach (byte approx in new byte[] { 0, 1 })
        {
            byte[] shortBox = [(byte)method, 0, approx];
            foreach (var channels in new[] { 1, 3, 4 })
            {
                Assert.NotNull(JpxImageLoader.Load(Jp2File(JpxCodestream(16, 16, channels), channels, null,
                    boxes: [(4, 0)], rawColr: [shortBox])));
                Assert.NotNull(JpxImageLoader.Load(Jp2File(JpxCodestream(16, 16, channels), channels, null,
                    boxes: [(1, 19)], rawColr: [shortBox])));
            }
        }
    }

    [Theory]
    [InlineData(new byte[] { 1, 0 })] // under 3 bytes: no METH
    [InlineData(new byte[] { 9, 0, 0 })] // a vendor method is read from 4 bytes
    public void Iso32000_2_7_4_9_ABoxThatHoldsNoAllowedMethodLeavesAVendorBoxWithoutAnAllowedSpace(byte[] shortBox)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(4, 0)], rawColr: [shortBox]);
        Assert.Contains("its only colour specification is a vendor",
            Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2)).Message);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AnIccBoxWhoseProfileEndsBeforeItsColourSpaceNamesNoSpaceWhateverFollowsIt()
    {
        // A METH 2 box of 22 bytes holds 19 profile bytes, one short of the colour-space signature (bytes 16 to 19).
        // The byte after the box inside the jp2h is not part of it: the signature "GRAY" is not read from it. Two
        // channels, because no device name has two components: the file keeps no name and the count of the profile
        // decides, which the profile of a signature read across the end of the box (one component) would refuse.
        byte[] box = [2, 0, 0, .. new byte[16], (byte)'G', (byte)'R', (byte)'A'];
        var jp2 = Jp2File(JpxCodestream(16, 16, 2), 2, null, rawColr: [box]);
        Assert.Null(ColourSpaceWritten(jp2));
        Assert.Null(ColourSpaceWritten(WithByteAfterColrBox(jp2, (byte)'Y')));

        // The same holds for the header check: a profile of 19 bytes whose version, class and first three colour-space
        // bytes are valid fails it, whatever byte follows the box, so the name the count chooses stays at three channels.
        byte[] valid19 = [2, 0, 0, .. new byte[8], 2, .. new byte[3], (byte)'m', (byte)'n', (byte)'t', (byte)'r',
            (byte)'R', (byte)'G', (byte)'B'];
        var cut = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [valid19]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(cut));
        Assert.Equal("DeviceRGB", ColourSpaceWritten(WithByteAfterColrBox(cut, (byte)' ')));
    }

    // The file with one more byte at the end of its jp2h box, which follows the last colr box, and the box length of the
    // jp2h grown by one.
    private static byte[] WithByteAfterColrBox(byte[] jp2, byte extra)
    {
        var at = jp2.AsSpan().IndexOf("jp2h"u8);
        var trailed = new byte[jp2.Length + 1];
        var end = at - 4 + System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(jp2.AsSpan(at - 4));
        jp2.AsSpan(0, end).CopyTo(trailed);
        trailed[end] = extra;
        jp2.AsSpan(end).CopyTo(trailed.AsSpan(end + 1));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(
            trailed.AsSpan(at - 4), System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(jp2.AsSpan(at - 4)) + 1);
        return trailed;
    }

    [Fact]
    public void Iso32000_2_7_4_9_AMethodOneBoxOfFourToSixBytesCountsAsABoxButNamesNoSpace()
    {
        // Four bytes are enough to be a box, and a METH 1 box under 7 bytes holds no enumerated value, so it is
        // the second colr box of the file: the lone-box rule no longer applies and the channel count chooses.
        byte[] sixBytes = [1, 0, 0, 0, 0, 0];
        foreach (var before in new[] { true, false })
        {
            byte[][] boxes = before ? [sixBytes, IccColr("RGB ")] : [IccColr("RGB "), sixBytes];
            var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: boxes);
            Assert.Equal("DeviceRGB", ColourSpaceWritten(jp2));
        }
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
        // Two stored components, so the bpcc box has the one entry per component that I.5.3.2 gives.
        var kind = new Kind("jp2-pal", Jp2File(JpxCodestream(16, 16, 2), 2, 16, [7, 3], palette: true), 16, 16, "DeviceRGB", 8,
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

    // A colr payload of METH 2 whose profile is a 128-byte header with the given data colour space (ICC.1, 7.2.6), the
    // version 2 and the display device class that the header check of the loader asks for (JpxImageLoader.IccHeaderPasses),
    // so the profile is one the loader can read as valid whenever its colour space is one of RGB, CMYK, GRAY and Lab.
    private static byte[] IccColr(string colourSpace, int profileLength = 128, byte version = 2, string deviceClass = "mntr")
    {
        byte[] profile =
        [
            .. new byte[8], version, .. new byte[3], .. System.Text.Encoding.ASCII.GetBytes(deviceClass),
            .. System.Text.Encoding.ASCII.GetBytes(colourSpace), .. new byte[Math.Max(0, profileLength - 20)],
        ];
        return [2, 0, 0, .. profile.AsSpan(0, Math.Min(profile.Length, profileLength))];
    }

    private static byte[] Jp2WithColr(int channels, byte[] colr, (int, int, int)[]? cdef = null) =>
        Jp2File(JpxCodestream(16, 16, channels), channels, null, rawColr: [colr], cdef: cdef);

    // The baseline enumerated spaces other than the device ones (ISO/IEC 15444-2:2004, M.9.2.4) have three components:
    // 14 CIELab, 18 sYCC, 20 e-sRGB, 21 ROMM-RGB, 24 e-sYCC.
    [Theory]
    [InlineData(3, 18)]
    [InlineData(3, 20)]
    [InlineData(3, 21)]
    [InlineData(3, 24)]
    [InlineData(3, 14)]
    public void Iso32000_2_7_4_9_AFileWithOneEnumeratedColourBoxWhoseComponentsTheColourChannelsHaveHasNoColorSpace(int channels,
        int enumerated)
    {
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-enum", Jp2File(JpxCodestream(16, 16, channels), channels,
            null, boxes: [(1, enumerated)]), 16, 16, "DeviceRGB", 8, "JPXDecode"))).Dict.Get(N("ColorSpace")));
    }

    // ISO 32000-2, 7.4.9: a ColorSpace that is present replaces the colour specification of the data, and 15444-1,
    // I.5.3.6, ties channels to colours only where a cdef box exists. A lone box whose space the channels do not fit
    // keeps the name the channel count chooses when that name has as many components as there are colour channels.
    [Theory]
    [InlineData(1, 18, "DeviceGray")] // sYCC takes three colour channels; one channel beside it keeps main's DeviceGray
    [InlineData(4, 18, "DeviceCMYK")]
    [InlineData(4, 21, "DeviceCMYK")]
    [InlineData(1, 14, "DeviceGray")]
    [InlineData(1, 20, "DeviceGray")]
    [InlineData(4, 24, "DeviceCMYK")]
    public void Iso32000_2_7_4_9_AFileWithOneEnumeratedColourBoxWhoseComponentsTheColourChannelsLackKeepsTheNameTheCountChooses(
        int channels, int enumerated, string name)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, null, boxes: [(1, enumerated)]);
        Assert.Equal(name, ColourSpaceWritten(jp2));
        Assert.Equal(Jp2Findings.None, JpxImageLoader.Load(jp2).Jp2Findings);
    }

    [Theory]
    [InlineData(2, 18)] // no device name has two components
    [InlineData(5, 18)]
    [InlineData(2, 20)]
    [InlineData(5, 21)]
    [InlineData(2, 14)]
    [InlineData(6, 24)]
    public void Iso32000_2_7_4_9_AFileWithOneEnumeratedColourBoxWhoseComponentsTheColourChannelsLackAndNoNameFitsIsRefused(
        int channels, int enumerated)
    {
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, null, boxes: [(1, enumerated)]);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its ihdr box has {Counted(channels, "channel")} and no cdef box, so every one is a colour channel", e.Message);
        AssertNoPluralOfOne(e.Message);
        Assert.Contains($"only colour specification is enumerated colour space {enumerated}", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
    }

    // ISO 32000-2, 7.4.9, limits the data to the baseline JPX colour spaces other than 19 (ISO/IEC 15444-2:2004,
    // M.9.2.4), CMYK (12) and ICC profiles, so a lone enumerated value outside them is refused whatever the channels
    // are, with or without a palette. The values are those of Table M.25 outside the baseline, the reserved ones in
    // between, and the ends of the 32-bit field (0x80000000 and above are negative as an int).
    public static TheoryData<int> NonBaselineEnumeratedValues() => new()
    {
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 22, 23, 25, 26, 99, 255, 65535,
        int.MaxValue, int.MinValue, -1,
    };

    [Theory]
    [MemberData(nameof(NonBaselineEnumeratedValues))]
    public void Iso32000_2_7_4_9_AFileWhoseOnlyColourSpecificationIsAnEnumeratedSpaceOutsideTheBaselineIsRefused(int enumerated)
    {
        var shown = (uint)enumerated;
        foreach (var channels in new[] { 1, 2, 3, 4, 5 })
        {
            var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, null, boxes: [(1, enumerated)]);
            var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
            Assert.Contains($"only colour specification is enumerated colour space {shown}, and ISO 32000-2, 7.4.9, allows", e.Message);
            Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        }
        var palette = Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(1, enumerated)], palette: true);
        Assert.Contains($"enumerated colour space {shown}",
            Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(palette)).Message);
    }

    [Theory]
    [InlineData(14)]
    [InlineData(18)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(24)]
    [InlineData(12)] // CMYK, which 7.4.9 allows on its own, takes the device branch
    [InlineData(16)]
    [InlineData(17)]
    public void Iso32000_2_7_4_9_AnEnumeratedSpaceOfTheBaselineOrCmykIsNotRefusedForItsValue(int enumerated)
    {
        var channels = enumerated == 17 ? 1 : enumerated == 12 ? 4 : 3;
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, null, boxes: [(1, enumerated)]);
        Assert.NotNull(JpxImageLoader.Load(jp2));
        // Not a lone box: a non-baseline value beside a baseline one is not refused for it.
        var two = Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(1, 1), (1, enumerated is 12 or 17 ? 16 : enumerated)]);
        Assert.NotNull(JpxImageLoader.Load(two));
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
    [InlineData("RGB ", 1, "DeviceGray")] // the name the count chooses has as many components as there are colour channels
    [InlineData("RGB ", 4, "DeviceCMYK")]
    [InlineData("GRAY", 3, "DeviceRGB")]
    [InlineData("GRAY", 4, "DeviceCMYK")]
    [InlineData("CMYK", 3, "DeviceRGB")]
    [InlineData("CMYK", 1, "DeviceGray")]
    [InlineData("2CLR", 3, "DeviceRGB")]
    [InlineData("5CLR", 4, "DeviceCMYK")]
    public void Iso32000_2_7_4_9_AFileWithOneIccProfileWhoseColourSpaceTheColourChannelsDoNotFitKeepsTheNameTheCountChooses(
        string space, int channels, string name)
    {
        var jp2 = Jp2WithColr(channels, IccColr(space));
        Assert.Equal(name, ColourSpaceWritten(jp2));
        Assert.Equal(Jp2Findings.None, JpxImageLoader.Load(jp2).Jp2Findings);
    }

    [Theory]
    [InlineData("RGB ", 2)] // no device name has two colour channels, and five have none either
    [InlineData("RGB ", 5)]
    [InlineData("GRAY", 2)]
    [InlineData("GRAY", 5)]
    [InlineData("CMYK", 2)]
    [InlineData("5CLR", 2)]
    [InlineData("5CLR", 6)]
    public void Iso32000_2_7_4_9_AFileWithOneIccProfileWhoseColourSpaceTheColourChannelsDoNotFitAndNoNameFitsIsRefused(
        string space, int channels)
    {
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2WithColr(channels, IccColr(space))));
        Assert.Contains("its only colour specification is an ICC profile of", e.Message);
        Assert.Contains($"its ihdr box has {Counted(channels, "channel")}", e.Message);
    }

    // ICC.1:2010, Table 19: the data colour spaces and their numbers of colours. A profile of each, beside the one
    // channel count that matches it (no ColorSpace written) and one that does not but whose name fits (the name is
    // written), tells a signature with a count from one without.
    [Theory]
    [InlineData("XYZ ", 3)]
    [InlineData("Lab ", 3)]
    [InlineData("Luv ", 3)]
    [InlineData("YCbr", 3)]
    [InlineData("Yxy ", 3)]
    [InlineData("RGB ", 3)]
    [InlineData("HSV ", 3)]
    [InlineData("HLS ", 3)]
    [InlineData("CMY ", 3)]
    [InlineData("3CLR", 3)]
    [InlineData("GRAY", 1)]
    [InlineData("CMYK", 4)]
    [InlineData("4CLR", 4)]
    [InlineData("2CLR", 2)]
    [InlineData("5CLR", 5)]
    [InlineData("6CLR", 6)]
    [InlineData("7CLR", 7)]
    [InlineData("8CLR", 8)]
    [InlineData("9CLR", 9)]
    [InlineData("ACLR", 10)]
    [InlineData("BCLR", 11)]
    [InlineData("CCLR", 12)]
    [InlineData("DCLR", 13)]
    [InlineData("ECLR", 14)]
    [InlineData("FCLR", 15)]
    public void Iso32000_2_7_4_9_EveryIccDataColourSpaceOfTable19HasItsNumberOfComponents(string space, int components)
    {
        // The colour space of a profile that passes the header check (RGB, CMYK, GRAY, Lab) is left to decide; any other
        // space fails the header check, so the name the count chooses stays where it has as many components (1, 3 or
        // 4), and ColorSpace is left out where no name does.
        string? fitting = components switch { 1 => "DeviceGray", 3 => "DeviceRGB", 4 => "DeviceCMYK", _ => null };
        bool passes = space is "RGB " or "CMYK" or "GRAY" or "Lab ";
        Assert.Equal(passes ? null : fitting, ColourSpaceWritten(Jp2WithColr(components, IccColr(space))));
        // One channel, or three where the profile has one component, mismatches it and takes the name of its own count.
        var channels = components == 1 ? 3 : 1;
        Assert.Equal(channels == 1 ? "DeviceGray" : "DeviceRGB", ColourSpaceWritten(Jp2WithColr(channels, IccColr(space))));
    }

    [Theory]
    [InlineData(19, "DeviceRGB")] // no header to read: the profile fails the header check, so the name the count chooses stays
    [InlineData(20, "DeviceRGB")] // the signature is the last four of the first 20 bytes: known, GRAY has one component
    [InlineData(21, "DeviceRGB")]
    [InlineData(128, "DeviceRGB")]
    public void Iso32000_2_7_4_9_AnIccProfileHasAHeaderToReadFromTwentyBytes(int profileLength, string? name)
    {
        // A GRAY profile over three channels: with a readable header it has one component against three colour
        // channels and the name the count chooses is written; with 19 bytes there is no header to read, so the profile
        // fails the header check and the same name is written.
        var jp2 = Jp2WithColr(3, IccColr("GRAY", profileLength));
        Assert.Equal(name, ColourSpaceWritten(jp2));
    }

    // A lone ICC profile is left to decide the colour space (no ColorSpace) only when its header passes the version below
    // 5, device class prtr, mntr, scnr or spac, and data colour space RGB, CMYK, GRAY or Lab checks. Otherwise the file
    // keeps the device name it had at 2.3.3, where that name fits the colour channels.
    [Fact]
    public void Iso32000_2_7_4_9_ALoneIccProfileWithAValidHeaderLeavesColorSpaceOutAndPassesVeraPdf()
    {
        // The library's own sRGB profile over three channels and its CMYK profile over four.
        foreach (var (profile, channels) in new[] { (IccProfiles.Srgb, 3), (IccProfiles.GenericCmyk, 4) })
        {
            var jp2 = Jp2WithColr(channels, [2, 0, 0, .. profile]);
            Assert.Null(ColourSpaceWritten(jp2));
            using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-valid-icc", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
            Assert.Empty(VeraFailures("2b", Save(doc)));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)] // the version test is a major version below 5, so 4 is left to decide
    public void Iso32000_2_7_4_9_ALoneIccProfileOfAMajorVersionBelowFiveIsLeftToDecideTheColourSpace(int version)
    {
        var jp2 = Jp2WithColr(3, IccColr("RGB ", 128, (byte)version));
        Assert.Null(ColourSpaceWritten(jp2));
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-version-icc", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Assert.Empty(VeraFailures("2b", Save(doc)));
    }

    [Theory]
    [InlineData("zero-class", 2, "    ", "RGB ")] // the header of a profile of zeros: no device class
    [InlineData("abstract-class", 2, "abst", "RGB ")]
    [InlineData("version-5", 5, "mntr", "RGB ")]
    [InlineData("version-6", 6, "mntr", "RGB ")]
    [InlineData("version-255", 255, "mntr", "RGB ")]
    [InlineData("hsv-space", 2, "mntr", "HSV ")]
    public void Iso32000_2_7_4_9_ALoneIccProfileWithADamagedHeaderKeepsTheDeviceName(
        string label, int version, string deviceClass, string colourSpace)
    {
        _ = label;
        var jp2 = Jp2WithColr(3, IccColr(colourSpace, 128, (byte)version, deviceClass));
        Assert.Equal("DeviceRGB", ColourSpaceWritten(jp2));
        using var doc = DocumentWith(PdfConformance.PdfA2b, new Kind("jp2-damaged-icc", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Assert.Empty(VeraFailures("2b", Save(doc)));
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
        // Four channels with one colour channel and an RGB profile: neither the profile nor the name the count
        // chooses (DeviceCMYK) has one component, so the file is refused.
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2WithColr(4, icc, Channels(1, 1, 1, 1))));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AnIccProfileWhoseComponentsAreNotKnownIsNotComparedAndAProfileWithNoHeaderEither()
    {
        // A profile signature outside Table 19 has no count, and a profile cut short before byte 20 has no header to
        // read, so ColorSpace is left out whatever the channel count is.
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
    [InlineData(1, 12, new[] { 0, 1, 2, 3 }, "DeviceGray")] // four entries for a one-channel image: capped at one
    [InlineData(3, 16, new[] { 0, 0, 1, 2 }, "DeviceRGB")] // channel 0 twice before the last distinct one
    [InlineData(3, 16, new[] { 0, 1, 1, 2, 2, 2 }, "DeviceRGB")]
    [InlineData(1, 12, new[] { 0, 0, 0 }, "DeviceGray")]
    [InlineData(3, 16, new[] { 0, 1, 2, 7 }, "DeviceRGB")] // a fourth entry for a channel the image lacks is ignored
    [InlineData(3, 16, new[] { 0, 1, 9 }, "DeviceRGB")] // channel 2 undescribed: two readings, and every channel (three) fits DeviceRGB
    [InlineData(3, 16, new[] { 7, 8, 9 }, "DeviceRGB")] // no entry describes a channel the image has
    [InlineData(1, 17, new[] { 4 }, "DeviceGray")]
    public void Iso32000_2_7_4_9_ACdefBoxCountsTheDistinctChannelsItNamesAndIgnoresEntriesForChannelsTheImageLacks(int channels,
        int enumerated, int[] colourEntries, string name)
    {
        // The reading is stated once on JpxImageLoader: a type 0 entry counts its channel once, however many entries
        // name it, and an entry for a channel the image does not have describes nothing. Rows with a repeated channel
        // before the last distinct one tell this count from one that stops at the first as many entries as there are
        // channels.
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        Assert.Equal(name, ColourSpaceWritten(Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef)));
    }

    [Theory]
    [InlineData(1, 16, new[] { 0, 1, 2 }, 1)] // one channel cannot hold three colours, whatever the entries say
    [InlineData(2, 17, new[] { 0, 1, 7 }, 2)] // greyscale over two described colour channels
    public void Iso32000_2_7_4_9_ACdefBoxThatDescribesEveryChannelButMarksTheWrongNumberOfColourChannelsIsRefused(int channels,
        int enumerated, int[] colourEntries, int colour)
    {
        // Every channel the image has is named by a type 0 entry, so the box is used and its entries decide.
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains(
            $"its cdef box marks {Counted(colour, "ordinary colour channel")},", e.Message);
        AssertNoPluralOfOne(e.Message);
    }

    // A cdef box that leaves a channel undescribed has two counts: the channels its type 0 entries name, and every
    // channel. The name is kept when it fits either, and the file is refused only when it fits neither.
    [Theory]
    [InlineData(4, 12, new[] { 0, 1, 2, 2 }, "DeviceCMYK")] // every channel: four; the box names three
    [InlineData(3, 16, new[] { 0, 1 }, "DeviceRGB")] // every channel: three; the box names two
    [InlineData(4, 12, new[] { 0, 1, 9 }, "DeviceCMYK")]
    [InlineData(3, 12, new[] { 0 }, "DeviceRGB")]
    public void Iso32000_2_7_4_9_ACdefBoxThatLeavesAChannelUndescribedKeepsANameThatFitsTheCountOfEveryChannel(int channels,
        int enumerated, int[] colourEntries, string name)
    {
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        Assert.Equal(name, ColourSpaceWritten(Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef)));
    }

    [Theory]
    [InlineData(4, 16, new[] { 0, 1, 2 }, "DeviceRGB")] // the box names three colour channels, which DeviceRGB has
    [InlineData(2, 17, new[] { 0 }, "DeviceGray")] // the box names one, which DeviceGray has; every channel would be two
    [InlineData(5, 17, new[] { 3 }, "DeviceGray")]
    public void Iso32000_2_7_4_9_ACdefBoxThatLeavesAChannelUndescribedKeepsANameThatFitsTheChannelsItNames(int channels,
        int enumerated, int[] colourEntries, string name)
    {
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        Assert.Equal(name, ColourSpaceWritten(Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef)));
    }

    [Theory]
    [InlineData(5, 16, new[] { 0, 1, 9 }, 2)] // names two (channel 9 is outside), every channel is five, DeviceRGB has three
    [InlineData(2, 17, new[] { 4 }, 0)] // names none, every channel is two, DeviceGray has one
    [InlineData(6, 17, new[] { 0, 1 }, 2)]
    public void Iso32000_2_7_4_9_ACdefBoxThatLeavesAChannelUndescribedIsRefusedWhenTheNameFitsNeitherCount(int channels,
        int enumerated, int[] colourEntries, int named)
    {
        var cdef = colourEntries.Select((cn, i) => (cn, 0, i + 1)).ToArray();
        var jp2 = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, cdef: cdef);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"its ihdr box has {Counted(channels, "channel")} and a cdef box that does not describe every one of them, " +
            $"so it has {Counted(channels, "colour channel")} counting every channel and {named} counting those the box names", e.Message);
    }

    [Fact]
    public void Iso32000_2_7_4_9_ALoneSyccBoxIsLeftWithNoColorSpaceWhenEitherCountOfAnIncompleteCdefBoxFitsIt()
    {
        // Every channel is four, the box names three: sYCC has three, so it fits the second count.
        var jp2 = Jp2File(JpxCodestream(16, 16, 4), 4, null, boxes: [(1, 18)], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]);
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-sycc-incomplete", jp2, 16, 16, "DeviceRGB", 8,
            "JPXDecode"))).Dict.Get(N("ColorSpace")));
    }

    [Theory]
    [InlineData(65535)]
    [InlineData(4)]
    [InlineData(0)]
    public void Iso32000_2_7_4_9_AnEntryForAChannelTheImageLacksBesideAnOpacityChannelDefinesNoColour(int asoc)
    {
        // Every colour already has an entry in range, so an extra type 0 entry for channel 9 (or 5) is ignored: the
        // colour channels are still three (one for grey), and the name written is the one the box names.
        byte[] codestream4 = JpxCodestream(16, 16, 4);
        var rgba = Jp2File(codestream4, 4, 16, cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0), (9, 0, asoc)]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(rgba));
        var graya = Jp2File(JpxCodestream(16, 16, 2), 2, 17, cdef: [(0, 0, 1), (1, 1, 0), (5, 0, asoc)]);
        Assert.Equal("DeviceGray", ColourSpaceWritten(graya));
        var five = Jp2File(JpxCodestream(16, 16, 5), 5, 16, cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0), (4, 0xFFFF, 0xFFFF),
            (9, 0, asoc), (10, 0, asoc == 0 ? 0xFFFF : 0)]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(five));
        // A lone sYCC box or an ICC profile of three colours beside the same box: no ColorSpace, three colour channels.
        var sycc = Jp2File(codestream4, 4, null, boxes: [(1, 18)], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0), (9, 0, asoc)]);
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-sycc-extra", sycc, 16, 16, "DeviceRGB", 8, "JPXDecode")))
            .Dict.Get(N("ColorSpace")));
        // No colr box: the name the four channels choose has four components, the colour channels are three: refused.
        var nocolr = Jp2File(codestream4, 4, null, cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 0), (9, 0, asoc)]);
        Assert.Contains("its cdef box marks 3 ordinary colour channels",
            Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(nocolr)).Message);
    }

    [Fact]
    public void Iso32000_2_7_4_9_ALoneSyccBoxWithACdefBoxThatDefinesThreeColoursIsWrittenWithNoColorSpace()
    {
        // Channel 2 is undescribed, so the box has two readings: every channel (three, which sYCC has) and the two it names.
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(1, 18)], cdef: [(0, 0, 1), (1, 0, 2), (9, 0, 3)]);
        Assert.Null(Written(ImageFile(PdfConformance.None, new Kind("jp2-sycc-cdef", jp2, 16, 16, "DeviceRGB", 8, "JPXDecode")))
            .Dict.Get(N("ColorSpace")));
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
    public void Iso32000_2_7_4_9_AColourChannelOfMoreThanThirtyEightBitsIsRefusedInEveryDocument()
    {
        // ISO 32000-2, 7.4.9, allows bits per sample from 1 to 38 inclusive (ISO/IEC 15444-1, Table I.6 gives the
        // field 7 bits and a value of one less). 38 bits passes; 39 does not, from a bpcc box, an ihdr box, or the
        // codestream, at one, three and four channels, and the Kernel and Layout loaders both refuse it.
        foreach (var channels in new[] { 1, 3, 4 })
            foreach (var depth in new[] { 38, 39, 49, 128 })
            {
                var enumerated = channels == 1 ? 17 : channels == 4 ? 12 : 16;
                var each = (byte)(depth - 1);
                var bpcc = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated, [.. Enumerable.Repeat(each, channels)]);
                var ihdr = Jp2File(JpxCodestream(16, 16, channels, depth - 1), channels, enumerated);
                ihdr[ihdr.AsSpan().IndexOf("ihdr"u8) + 4 + 8 + 2] = each;
                var bare = JpxCodestream(16, 16, channels, depth - 1);
                var noJp2h = Jp2File(JpxCodestream(16, 16, channels, depth - 1), channels, null, noJp2h: true);
                var noIhdr = Jp2File(JpxCodestream(16, 16, channels, depth - 1), channels, enumerated, noIhdr: true);
                foreach (var bytes in new[] { bpcc, ihdr, bare, noJp2h, noIhdr })
                {
                    if (depth == 38)
                    {
                        Assert.Equal(Jp2Findings.None, JpxImageLoader.Load(bytes).Jp2Findings);
                        continue;
                    }
                    var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(bytes));
                    Assert.Contains($"a colour channel is {depth} bits deep, and ISO 32000-2, 7.4.9, allows bits per sample from 1 to 38",
                        e.Message);
                    Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(bytes));
                }
            }
    }

    [Fact]
    public void Iso32000_2_7_4_9_ADepthOverThirtyEightBitsIsOnlyJudgedOnColourChannelsAndOnFilesWhoseChannelsAreRead()
    {
        // bpcc 8, 8, 8 and 49 bits, with a cdef box that makes the fourth an opacity channel: only colour channels count.
        var opacity = Jp2File(JpxCodestream(16, 16, 4), 4, 16, [7, 7, 7, 0x30], cdef: Channels(3, 1));
        Assert.NotNull(JpxImageLoader.Load(opacity));
        var named = Jp2File(JpxCodestream(16, 16, 4), 4, 12, [7, 7, 0x30, 7], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]);
        Assert.Contains("49 bits deep", Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(named)).Message);
        // A palette changes which stored components are colour channels, and the palette is not read.
        var palette = Jp2File(JpxCodestream(16, 16, 1), 1, 16, [0x30], palette: true);
        Assert.NotNull(JpxImageLoader.Load(palette));
    }

    // ── A reading of an incomplete cdef box keeps the file only if the whole file is valid under it ──────────

    // The ihdr BPC byte of a JP2 file with no bpcc box: the depth less one.
    private static byte[] WithIhdrDepth(byte[] jp2, int depth)
    {
        byte[] copy = [.. jp2];
        copy[copy.AsSpan().IndexOf("ihdr"u8) + 4 + 8 + 2] = (byte)(depth - 1);
        return copy;
    }

    public static TheoryData<string, byte[], string, string> FilesNoReadingOfWhichIsValid()
    {
        // Each file is invalid under every reading of its cdef box: under one the name has the wrong number of
        // components or no colour channel exists, under the other a colour channel is deeper than 38 bits.
        const string RgbName = "DeviceRGB, the colour space the loader would write, has 3 components";
        const string Every = "counting every channel (";
        const string Named = "counting those the box names (";
        return new TheoryData<string, byte[], string, string>
        {
            // bpcc 8, 8, 49 over sRGB, channels 0 and 1 named: every channel is three (DeviceRGB) and 49 bits deep,
            // and the two named have the wrong name
            { "depth49-rgb3", Jp2File(JpxCodestream(16, 16, 3, depths: [8, 8, 49]), 3, 16, [7, 7, 0x30],
                cdef: [(0, 0, 1), (1, 0, 2)]),
                $"{Every}3 colour channels), a colour channel is 49 bits deep", $"{Named}2 colour channels), {RgbName}" },
            { "bpcc39-rgb3", Jp2File(JpxCodestream(16, 16, 3, depths: [8, 8, 39]), 3, 16, [7, 7, 38],
                cdef: [(0, 0, 1), (1, 0, 2)]),
                $"{Every}3 colour channels), a colour channel is 39 bits deep", $"{Named}2 colour channels), {RgbName}" },
            // CMYK over four channels with the undescribed fourth 39 bits deep: the name fits four, which is every
            // channel and not the three that are named
            { "bpcc39-cmyk4", Jp2File(JpxCodestream(16, 16, 4, depths: [8, 8, 8, 39]), 4, 12, [7, 7, 7, 38],
                cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]),
                $"{Every}4 colour channels), a colour channel is 39 bits deep",
                $"{Named}3 colour channels), DeviceCMYK, the colour space the loader would write, has 4 components" },
            // A CMYK box then an sRGB box: the name written is DeviceRGB, and DeviceCMYK is the alternative
            // the CMYK box allows. The four channels fit that alternative, so the every-channel reading
            // fails depth only, and the two named channels fit neither, which the message says by naming
            // both.
            { "cmyk-box-then-srgb", Jp2File(JpxCodestream(16, 16, 4, depths: [8, 8, 8, 39]), 4, null, [7, 7, 7, 38],
                boxes: [(1, 12), (1, 16)], cdef: [(0, 0, 1), (1, 0, 2)]),
                $"{Every}4 colour channels), a colour channel is 39 bits deep, and ISO",
                $"{Named}2 colour channels), {RgbName}, and DeviceCMYK, which a colr box that names CMYK allows, has 4 components" },
            // A cdef box with no entry names no channel, so the named reading has no colour channel
            { "empty-cdef-ihdr39", WithIhdrDepth(Jp2File(JpxCodestream(16, 16, 3), 3, 16, cdef: []), 39),
                $"{Every}3 colour channels), a colour channel is 39 bits deep", $"{Named}0 colour channels), {RgbName}" },
            { "entry-for-channel-5-ihdr39", WithIhdrDepth(Jp2File(JpxCodestream(16, 16, 1), 1, 17, cdef: [(5, 0, 1)]), 39),
                $"{Every}1 colour channel), a colour channel is 39 bits deep",
                $"{Named}0 colour channels), DeviceGray, the colour space the loader would write, has 1 component" },
            // An entry for a channel the image lacks leaves channel 2 undescribed
            { "entry-for-channel-9-ihdr39", WithIhdrDepth(Jp2File(JpxCodestream(16, 16, 3), 3, 16,
                cdef: [(0, 0, 1), (1, 0, 2), (9, 0, 3)]), 39),
                $"{Every}3 colour channels), a colour channel is 39 bits deep", $"{Named}2 colour channels), {RgbName}" },
        };
    }

    [Theory]
    [MemberData(nameof(FilesNoReadingOfWhichIsValid))]
    public void Iso32000_2_7_4_9_AFileWithAnIncompleteCdefBoxIsRefusedWhenNoReadingOfItIsValidInBothChecks(string label,
        byte[] jp2, string everyChannel, string namedChannels)
    {
        // The principle on JpxImageLoader: a reading keeps the file only if the name written has its count and every
        // colour channel of it is 1 to 38 bits deep. Here one of the two checks fails under each reading, though each
        // check passes under some reading, and the message names the failed check of each reading.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains("the file is valid under neither reading", e.Message);
        Assert.Contains(everyChannel, e.Message);
        Assert.Contains(namedChannels, e.Message);
        AssertNoPluralOfOne(e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        Assert.NotEmpty(label);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AnIncompleteCdefBoxOverOneChannelCountsItInTheSingular()
    {
        // One channel and a cdef box with no entry: the every-channel reading has one colour
        // channel and the named reading none, and the sentence that gives both counts says
        // "1 colour channel counting".
        var jp2 = Jp2File(JpxCodestream(16, 16, 1), 1, 16, cdef: []);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains("so it has 1 colour channel counting every channel and 0 counting " +
            "those the box names", e.Message);
        AssertNoPluralOfOne(e.Message);
    }

    // A count of 1 takes the singular noun in the messages that quote one. The text is searched for the
    // plural of each noun after a space, so a message that writes " 1 channels" fails here. The label of a
    // reading, "(1 colour channels)", has no space before the "1" and is pinned by its own test.
    private static void AssertNoPluralOfOne(string message)
    {
        string[] plurals =
            [" 1 components", " 1 channels", " 1 colour channels", " 1 ordinary colour channels",
                " 1 entries"];
        foreach (var plural in plurals)
            Assert.DoesNotContain(plural, message);
    }

    private const string Deep39 =
        "a colour channel is 39 bits deep, and ISO 32000-2, 7.4.9, allows bits per sample from 1 to 38 inclusive";

    // Closes a two-reading refusal in which some reading failed the name check; one that failed on depth
    // alone ends at the depth sentence.
    private const string NameCitation =
        " (ISO 32000-2, 7.4.9: the ordinary colour channels shall match the components of the colour space).";

    public static TheoryData<string, byte[], string, string> LoneBoxFilesNoReadingOfWhichIsValid()
    {
        const string RgbInstead = "DeviceRGB, the colour space the loader would write instead, has 3 components";
        const string NoCount = "an ICC profile whose component count the loader cannot read";
        return new TheoryData<string, byte[], string, string>
        {
            // sYCC has three components and so does DeviceRGB: the every-channel reading fails depth only, the two
            // named channels fail the name check only
            { "sycc-bpcc39", Jp2File(JpxCodestream(16, 16, 3, depths: [8, 8, 39]), 3, null, [7, 7, 38], boxes: [(1, 18)],
                cdef: [(0, 0, 1), (1, 0, 2)]),
                $"counting every channel (3 colour channels), {Deep39}; counting those the box names (2 colour channels), " +
                $"its only colour specification is enumerated colour space 18, which has 3 components and {RgbInstead}",
                NameCitation },
            // An ICC profile of no readable count fits any reading that has a colour channel: both fail depth only
            { "icc-short-both-deep", Jp2File(JpxCodestream(16, 16, 3, depths: [39, 39, 39]), 3, null, [38, 38, 38],
                boxes: [(2, 0)], cdef: [(0, 0, 1), (1, 0, 2)]),
                $"counting every channel (3 colour channels), {Deep39}; counting those the box names (2 colour channels), " +
                $"{Deep39}", "." },
            { "icc-xxxx-both-deep", Jp2File(JpxCodestream(16, 16, 3, depths: [39, 39, 39]), 3, null, [38, 38, 38],
                rawColr: [IccColr("XXXX")], cdef: [(0, 0, 1), (1, 0, 2)]),
                $"counting every channel (3 colour channels), {Deep39}; counting those the box names (2 colour channels), " +
                $"{Deep39}", "." },
            // A cdef box that names only an opacity channel leaves the named reading with no colour channel, which no
            // space fits, a count or not
            { "icc-short-opacity-only-ihdr39", WithIhdrDepth(Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(2, 0)],
                cdef: [(2, 1, 0)]), 39),
                $"counting every channel (3 colour channels), {Deep39}; counting those the box names (0 colour channels), " +
                $"its only colour specification is {NoCount} and {RgbInstead}, and a colour space has at least one component " +
                "but this reading has no colour channel", NameCitation },
            { "icc-xxxx-empty-cdef-ihdr39", WithIhdrDepth(Jp2File(JpxCodestream(16, 16, 3), 3, null,
                rawColr: [IccColr("XXXX")], cdef: []), 39),
                $"counting every channel (3 colour channels), {Deep39}; counting those the box names (0 colour channels), " +
                $"its only colour specification is {NoCount} and {RgbInstead}, and a colour space has at least one component " +
                "but this reading has no colour channel", NameCitation },
            { "icc-rgb-opacity-only-ihdr39", WithIhdrDepth(Jp2File(JpxCodestream(16, 16, 3), 3, null,
                rawColr: [IccColr("RGB ")], cdef: [(2, 1, 0)]), 39),
                $"counting every channel (3 colour channels), {Deep39}; counting those the box names (0 colour channels), " +
                $"its only colour specification is an ICC profile of 3 components and {RgbInstead}", NameCitation },
        };
    }

    [Theory]
    [MemberData(nameof(LoneBoxFilesNoReadingOfWhichIsValid))]
    public void Iso32000_2_7_4_9_ALoneColourBoxFileNoReadingOfWhichIsValidIsRefusedNamingOnlyTheChecksEachReadingFails(
        string label, byte[] jp2, string perReading, string tail)
    {
        // The name-match citation closes the message only where a reading failed the name check.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains($"the file is valid under neither reading: {perReading}{tail}", e.Message);
        if (tail == ".")
            Assert.DoesNotContain("shall match the components", e.Message);
        Assert.DoesNotContain("components and DeviceRGB, the colour space the loader would write instead, has 3 components and",
            e.Message);
        Assert.DoesNotContain("of  components", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        Assert.NotEmpty(label);
    }

    public static TheoryData<string, byte[]> LoneBoxFilesWithOneReadingOfNoColourChannel()
    {
        (int, int, int)[] allUnspecified = [(0, 65535, 65535), (1, 65535, 65535), (2, 65535, 65535)];
        (int, int, int)[] allOpacity = [(0, 1, 0), (1, 1, 0), (2, 1, 0)];
        return new TheoryData<string, byte[]>
        {
            { "icc-short-unspecified", Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(2, 0)], cdef: allUnspecified) },
            { "icc-short-opacity", Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(2, 0)], cdef: allOpacity) },
            { "icc-xxxx-unspecified", Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [IccColr("XXXX")],
                cdef: allUnspecified) },
            { "icc-rgb-unspecified", Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [IccColr("RGB ")],
                cdef: allUnspecified) },
        };
    }

    [Theory]
    [MemberData(nameof(LoneBoxFilesWithOneReadingOfNoColourChannel))]
    public void Iso32000_2_7_4_9_ALoneColourBoxFileWhoseOnlyReadingHasNoColourChannelIsRefused(string label, byte[] jp2)
    {
        // A cdef box that describes every channel and marks none as colour has one reading of no colour
        // channel. No colour space has no components, with a count the loader can read or without.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains("its cdef box marks 0 ordinary colour channels, but its only colour specification is", e.Message);
        Assert.DoesNotContain("of  components", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(jp2));
        Assert.NotEmpty(label);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AFileWithAnIncompleteCdefBoxIsKeptUnderTheReadingThatIsValidInBothChecks()
    {
        // Channel 0 is 39 bits deep and undescribed, channel 1 is named and 8 bits deep, and the name has one component:
        // the named reading passes both checks and the every-channel reading passes neither.
        var grey = Jp2File(JpxCodestream(16, 16, 2, depths: [39, 8]), 2, 17, [38, 7], cdef: [(1, 0, 1)]);
        Assert.Equal("DeviceGray", ColourSpaceWritten(grey));
        // The finding of ISO 19005-2, 6.2.8.3, is judged under that reading too: one colour channel, so one depth.
        Assert.Equal(Jp2Findings.None, JpxImageLoader.Load(grey).Jp2Findings);
        // Where the every-channel reading passes both checks it is the one kept, so its mixed depths are found.
        var mixed = Jp2File(JpxCodestream(16, 16, 3, depths: [8, 8, 16]), 3, 16, [7, 7, 15], cdef: [(0, 0, 1), (1, 0, 2)]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(mixed));
        Assert.Equal(Jp2Findings.ColourDepths, JpxImageLoader.Load(mixed).Jp2Findings);
    }

    [Fact]
    public void Iso32000_2_7_4_9_ALoneBoxWhoseSpaceHasNoCountIsKeptUnderTheReadingWhoseChannelsAreInRange()
    {
        // An ICC profile of a colour space that Table 19 does not list has no count, so either reading fits it. The
        // every-channel reading has a channel of 39 bits, so the reading of the two named channels is the one kept, and
        // the file, written with no ColorSpace, has two colour channels, which the Layout save reports.
        var jp2 = Jp2File(JpxCodestream(16, 16, 3, depths: [8, 8, 39]), 3, null, [7, 7, 38], rawColr: [IccColr("XXXX")],
            cdef: [(0, 0, 1), (1, 0, 2)]);
        Assert.Null(ColourSpaceWritten(jp2));
        Assert.Equal(Jp2Findings.ColourChannelCount, JpxImageLoader.Load(jp2).Jp2Findings);
        // With every channel 8 bits deep both readings are valid, and the every-channel reading is the one kept: three
        // colour channels, which 6.2.8.3 allows, where the named reading would have two.
        var shallow = Jp2File(JpxCodestream(16, 16, 3), 3, null, [7, 7, 7], rawColr: [IccColr("XXXX")],
            cdef: [(0, 0, 1), (1, 0, 2)]);
        Assert.Equal(Jp2Findings.None, JpxImageLoader.Load(shallow).Jp2Findings);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AnIncompleteCdefBoxUnderALoneSpaceThatOnlyTheNamedChannelsFitReportsTheNamedCount()
    {
        // A lone sYCC box (three components) over five channels, three of them named: the named reading is the one the
        // space fits, so the colour count is three and the file is not found to have another number of colour channels.
        var jp2 = Jp2File(JpxCodestream(16, 16, 5), 5, null, boxes: [(1, 18)], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]);
        Assert.Null(ColourSpaceWritten(jp2));
        Assert.Equal(Jp2Findings.None, JpxImageLoader.Load(jp2).Jp2Findings);
    }

    [Fact]
    public void Iso32000_2_7_4_9_ACmykBoxOverAnIncompleteCdefBoxThatNamesFourOfFiveChannelsIsWrittenAsDeviceCmyk()
    {
        // Every channel is five and the name the count chooses (DeviceRGB) has three: the four named channels are the
        // reading that CMYK fits.
        var jp2 = Jp2File(JpxCodestream(16, 16, 5), 5, 12, cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 0, 4)]);
        Assert.Equal("DeviceCMYK", ColourSpaceWritten(jp2));
    }

    // The enumerated colour space the name of each channel count is written for: greyscale, sRGB, CMYK.
    private static int EnumeratedFor(int channels) => channels switch { 1 => 17, 3 => 16, _ => 12 };

    // A count with its noun in the number the loader's messages give it ("1 channel", "2 channels").
    private static string Counted(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static byte[] BpccOf(int count, bool deepLast) =>
        [.. Enumerable.Range(0, count).Select(i => (byte)(deepLast && i == count - 1 ? 38 : 7))];

    [Theory]
    [InlineData(1, 1, false, false)]
    [InlineData(1, 2, false, false)]
    [InlineData(1, 1, true, false)]
    [InlineData(1, -1, false, false)]
    [InlineData(3, 1, false, false)]
    [InlineData(3, 2, false, false)]
    [InlineData(3, 1, true, false)]
    [InlineData(3, -1, false, false)]
    [InlineData(3, -2, false, false)]
    [InlineData(3, -1, true, false)]
    [InlineData(4, 1, false, false)]
    [InlineData(4, 2, false, false)]
    [InlineData(4, 1, true, false)]
    [InlineData(4, -1, false, false)]
    [InlineData(4, -1, true, false)]
    [InlineData(3, 1, false, true)]
    [InlineData(3, -1, false, true)]
    public void Iso32000_2_7_4_9_ABpccBoxWhoseEntryCountIsNotTheChannelCountIsRefusedWhateverItsDepths(
        int channels, int difference, bool deepLast, bool palette)
    {
        // ISO/IEC 15444-1, I.5.3.2: one entry per channel, so the count equals NC, longer or shorter. The box is
        // refused for its count and the message says nothing of a depth, also where the last entry is 39 bits deep.
        var count = channels + difference;
        var bytes = Jp2File(JpxCodestream(16, 16, channels), channels, EnumeratedFor(channels), BpccOf(count, deepLast),
            palette: palette);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(bytes));
        var entries = count == 1 ? "1 entry" : $"{count} entries";
        Assert.Contains($"its bpcc box has {entries} and the image has {Counted(channels, "channel")}, so it is not a conforming JP2 file", e.Message);
        Assert.Contains("I.5.3.2", e.Message);
        Assert.DoesNotContain("bits deep", e.Message);
        Assert.DoesNotContain("a colour channel is", e.Message);
    }

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(3, false, false)]
    [InlineData(4, false, false)]
    [InlineData(3, true, false)]
    [InlineData(3, false, true)]
    public void Iso32000_2_7_4_9_ABpccBoxWithOneEntryPerChannelIsWritten(int channels, bool differentDepths, bool palette)
    {
        // The control of the test above: the count is NC, so the file keeps the bytes it was written with.
        byte[] bpcc = differentDepths ? [.. BpccOf(channels, false).Select(b => (byte)(b - 3))] : BpccOf(channels, false);
        if (differentDepths)
            bpcc[0] = 7;
        var bytes = Jp2File(JpxCodestream(16, 16, channels), channels, EnumeratedFor(channels), bpcc, palette: palette);
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2", bytes, 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Equal(bytes, image.Raw);
    }

    [Fact]
    public void Iso32000_2_7_4_9_ABpccBoxIsCountedAgainstTheCodestreamWhenTheJp2hBoxHasNoUsableIhdr()
    {
        // With no ihdr box the channel count is the codestream's: three, so a four-entry box is refused and a
        // three-entry one is written.
        var longer = Jp2File(JpxCodestream(16, 16, 3), 3, 16, BpccOf(4, false), noIhdr: true);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(longer));
        Assert.Contains("its bpcc box has 4 entries and the image has 3 channels", e.Message);
        var equal = Jp2File(JpxCodestream(16, 16, 3), 3, 16, BpccOf(3, false), noIhdr: true);
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2", equal, 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Equal(equal, image.Raw);
    }

    [Fact]
    public void Iso32000_2_7_4_9_ACdefBoxThatDescribesEveryChannelHasOneReadingAndItsColourChannelsAreJudgedForDepth()
    {
        // Every channel is named, so there is one reading, and its third colour channel is 49 bits deep.
        var deep = Jp2File(JpxCodestream(16, 16, 3), 3, 16, [7, 7, 0x30], cdef: Channels(3));
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(deep));
        Assert.Contains("a colour channel is 49 bits deep", e.Message);
        Assert.DoesNotContain("valid under neither reading", e.Message);
    }

    public static TheoryData<string, byte[], int> FilesWithAWrongBpccCountThatAnotherCheckAlsoRefuses()
    {
        var three = JpxCodestream(16, 16, 3);
        return new TheoryData<string, byte[], int>
        {
            // sRGB over an incomplete cdef box: neither reading is valid, and the entry that is 39 bits deep must not
            // be what the message is about
            { "short-two-readings", Jp2File(three, 3, 16, [7, 38], cdef: [(0, 0, 1), (1, 0, 2)]), 2 },
            { "long-two-readings", Jp2File(three, 3, 16, [7, 7, 38, 7], cdef: [(0, 0, 1), (1, 0, 2)]), 4 },
            // A greyscale name over three channels, and an ICC profile with no count over a cdef box that marks no
            // colour channel: each is refused for its colour space too
            { "short-name-fails", Jp2File(three, 3, 17, [7, 7]), 2 },
            { "long-lone-icc-no-colour-channel", Jp2File(three, 3, null, [7, 7, 7, 7], rawColr: [IccColr("XXXX")],
                cdef: [(0, 1, 0), (1, 1, 0), (2, 1, 0)]), 4 },
            // A vendor colr box is refused for the colour specification too, but the count comes first and
            // is the message given
            { "short-vendor-colr", Jp2File(three, 3, null, [7, 7], rawColr: [[7, 0, 0, 0, 0, 0, 0]]), 2 },
        };
    }

    [Theory]
    [MemberData(nameof(FilesWithAWrongBpccCountThatAnotherCheckAlsoRefuses))]
    public void Iso32000_2_7_4_9_ABpccBoxOfAWrongEntryCountIsRefusedForItsCountBeforeTheColourSpaceIsJudged(
        string label, byte[] jp2, int count)
    {
        // The count is judged first, so a file that also fails a reading check gets the count message and not
        // one that names a depth or a colour space.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        var entries = count == 1 ? "1 entry" : $"{count} entries";
        Assert.Contains($"its bpcc box has {entries} and the image has 3 channels", e.Message);
        Assert.DoesNotContain("bits deep", e.Message);
        Assert.DoesNotContain("valid under neither reading", e.Message);
        Assert.NotEmpty(label);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AFileWhoseReadingsFailOnDepthAloneIsRefusedWithoutCitingTheNameCheck()
    {
        // A CMYK box then an sRGB box over four channels, three named by the cdef box: the named reading fits
        // DeviceRGB and the every-channel reading fits the DeviceCMYK that the CMYK box allows, and every colour
        // channel is 39 bits deep, so each reading fails the depth check and neither fails the name check.
        var jp2 = Jp2File(JpxCodestream(16, 16, 4, depths: [39, 39, 39, 39]), 4, null, [38, 38, 38, 38],
            boxes: [(1, 12), (1, 16)], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        Assert.Contains("the file is valid under neither reading: counting every channel (4 colour channels), " + Deep39 +
            "; counting those the box names (3 colour channels), " + Deep39 + ".", e.Message);
        Assert.DoesNotContain("shall match the components", e.Message);
        Assert.DoesNotContain("the colour space the loader would write", e.Message);
    }

    [Fact]
    public void Iso32000_2_7_4_9_TheMessageForOneReadingNamesTheDeviceCmykAlternativeOfACmykBox()
    {
        // Two channels and no cdef box: one reading. The CMYK box allows DeviceCMYK as well as the name the count
        // chooses, and neither has two components.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(JpxCodestream(16, 16, 2), 2, 12)));
        Assert.Contains("DeviceRGB, the colour space the loader would write, has 3 components, and DeviceCMYK, " +
            "which a colr box that names CMYK allows, has 4 components", e.Message);
        // Without a CMYK box the alternative is not named.
        var rgb = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(JpxCodestream(16, 16, 2), 2, 16)));
        Assert.DoesNotContain("DeviceCMYK", rgb.Message);
    }

    [Fact]
    public void Iso32000_2_7_4_9_TheNameTheCountChoosesIsTriedOverEveryReadingBeforeDeviceCmykIs()
    {
        // Four channels, the first three named by the cdef box, 8, 8, 8 and 16 bits deep. After a CMYK box and an sRGB
        // box the name is DeviceRGB, and it fits the named reading, which is kept although the every-channel reading
        // would fit DeviceCMYK: the depth difference of the fourth channel is not one of the colour channels' depths.
        var cmykThenSrgb = Jp2File(JpxCodestream(16, 16, 4, depths: [8, 8, 8, 16]), 4, null, [7, 7, 7, 15],
            boxes: [(1, 12), (1, 16)], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]);
        Assert.Equal("DeviceRGB", ColourSpaceWritten(cmykThenSrgb));
        Assert.False(JpxImageLoader.Load(cmykThenSrgb).Jp2Findings.HasFlag(Jp2Findings.ColourDepths));
        // After an sRGB box and a CMYK box the name is DeviceCMYK, which fits the every-channel reading, tried first.
        var srgbThenCmyk = Jp2File(JpxCodestream(16, 16, 4, depths: [8, 8, 8, 16]), 4, null, [7, 7, 7, 15],
            boxes: [(1, 16), (1, 12)], cdef: [(0, 0, 1), (1, 0, 2), (2, 0, 3)]);
        Assert.Equal("DeviceCMYK", ColourSpaceWritten(srgbThenCmyk));
        Assert.True(JpxImageLoader.Load(srgbThenCmyk).Jp2Findings.HasFlag(Jp2Findings.ColourDepths));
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
        // METH 4 is a vendor colour specification, which 6.2.8.3 does not allow; so is any other value outside 1 to 3. A
        // file with only such a box is refused (7.4.9), so an sRGB box with an APPROX of 1 stands beside it, and the
        // method is the only finding.
        var jp2 = Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [[(byte)method, 0, 0, 0, 0, 0, 0], [1, 0, 1, 0, 0, 0, 16]]);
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
