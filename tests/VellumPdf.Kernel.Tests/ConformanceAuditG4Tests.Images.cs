// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Images;
using VellumPdf.Layout.Elements;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG2Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG4Support;
using LayoutDiagnosticCode = VellumPdf.Layout.LayoutDiagnosticCode;
using LayoutDiagnosticSeverity = VellumPdf.Layout.LayoutDiagnosticSeverity;
using LayoutDocumentType = VellumPdf.Layout.Document;
using LayoutElementKind = VellumPdf.Layout.LayoutElementKind;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The ISO audit of graphics and images (group G4), one test per clause. The clause inventory, the
/// feature matrix and the verdicts are in <c>docs/conformance-v2.4.md</c>. Every fixture is
/// generated here from each format's own layout, with fonts from the tree, and each test first
/// checks that the construct is in the file before it asserts values against the clause. A
/// requirement the code violates has a test that is skipped, with the gap's label in the reason, so
/// the assertion is ready for the fix.
/// </summary>
/// <remarks>
/// ISO 19005-2 is not held in the repository: its clause numbers come from a reading of the
/// standard, and the test names use them as written there. The other standards are the
/// copies in <c>docs/iso</c>. veraPDF has no rule for several requirements below (the consistency
/// of an image dictionary with its data, a soft-mask image's restrictions, a colour-key range, the
/// word spacing of a composite font), so the tests assert the written keys, operands and bytes
/// directly and use the oracles as a second reading.
/// </remarks>
public sealed partial class ConformanceAuditG4Tests
{
    // ── The image kinds: one input for each thing a loader reads, and what it must write ─────────

    /// <summary>What a loader must write for one input: the dictionary values and the decoded samples.</summary>
    public sealed record Kind(
        string Name, byte[] Bytes, int Width, int Height, string ColorSpace, int? Bpc, string Filter,
        string? Samples = null, int SMaskBpc = 0, string? SMask = null, int[]? Mask = null)
    {
        public override string ToString() => Name;
    }

    private static uint[] RedGreenMap()
    {
        var map = new uint[768];
        map[0] = 0xFF00; // index 0: red
        map[256 + 1] = 0xFF00; // index 1: green
        return map;
    }

    private static readonly Dictionary<string, Kind> KindTable = BuildKinds();

    private static Dictionary<string, Kind> BuildKinds()
    {
        var kinds = new List<Kind>
        {
            // PNG: every colour type and depth, the soft mask of an alpha channel, a colour key.
            new("png-grey8", Png(2, 2, 8, 0, [0, 0x80, 0xFF, 0x40], 2), 2, 2, "DeviceGray", 8, "FlateDecode", "0080FF40"),
            new("png-grey1", Png(8, 1, 1, 0, [0xA5], 1), 8, 1, "DeviceGray", 8, "FlateDecode", "FF00FF0000FF00FF"),
            new("png-grey2", Png(4, 1, 2, 0, [0x1B], 1), 4, 1, "DeviceGray", 8, "FlateDecode", "0055AAFF"),
            new("png-grey16", Png(2, 1, 16, 0, [0x12, 0x34, 0xAB, 0xCD], 4), 2, 1, "DeviceGray", 16, "FlateDecode", "1234ABCD"),
            new("png-rgb8", Png(2, 1, 8, 2, [255, 0, 0, 0, 255, 0], 6), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00"),
            new("png-rgb16", Png(1, 1, 16, 2, [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC], 6), 1, 1, "DeviceRGB", 16, "FlateDecode", "123456789ABC"),
            new("png-rgba8", Png(2, 1, 8, 6, [255, 0, 0, 128, 0, 255, 0, 255], 8), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00", 8, "80FF"),
            new("png-rgba16", Png(1, 1, 16, 6, [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0x80, 0x00], 8), 1, 1, "DeviceRGB", 16, "FlateDecode", "123456789ABC", 16, "8000"),
            new("png-grey-alpha8", Png(2, 1, 8, 4, [10, 128, 200, 255], 4), 2, 1, "DeviceGray", 8, "FlateDecode", "0AC8", 8, "80FF"),
            new("png-palette8-alpha", Png(2, 1, 8, 3, [0, 1], 2, [255, 0, 0, 0, 255, 0], [0, 255]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00", 8, "00FF"),
            new("png-palette4", Png(2, 1, 4, 3, [0x01], 1, [255, 0, 0, 0, 255, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00"),
            new("png-palette1", Png(8, 1, 1, 3, [0xA5], 1, [0, 0, 0, 255, 255, 255]), 8, 1, "DeviceRGB", 8, "FlateDecode", "FFFFFF000000FFFFFF000000000000FFFFFF000000FFFFFF"),
            new("png-grey-key8", Png(2, 1, 8, 0, [0x10, 0x80], 2, null, [0, 0x10]), 2, 1, "DeviceGray", 8, "FlateDecode", "1080", Mask: [16, 16]),
            new("png-grey-key4", Png(2, 1, 4, 0, [0x5A], 1, null, [0, 5]), 2, 1, "DeviceGray", 8, "FlateDecode", "55AA", Mask: [85, 85]),
            new("png-rgb-key8", Png(2, 1, 8, 2, [255, 0, 0, 0, 255, 0], 6, null, [0, 255, 0, 0, 0, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00", Mask: [255, 255, 0, 0, 0, 0]),
            // A tRNS word with bits above the depth: the key is the word masked to the depth.
            new("png-grey-key8-stray-bits", Png(2, 1, 8, 0, [0x10, 0x80], 2, null, [0x01, 0x10]), 2, 1, "DeviceGray", 8, "FlateDecode", "1080", Mask: [16, 16]),
            new("png-grey-key4-stray-bits", Png(2, 1, 4, 0, [0x5A], 1, null, [0x00, 0x15]), 2, 1, "DeviceGray", 8, "FlateDecode", "55AA", Mask: [85, 85]),
            new("png-rgb-key8-stray-bits", Png(2, 1, 8, 2, [255, 0, 0, 0, 255, 0], 6, null, [0x01, 0xFF, 0, 0, 0, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00", Mask: [255, 255, 0, 0, 0, 0]),

            // JPEG passes through; the frame header decides the colour space.
            new("jpeg-grey", Jpeg(4, 2, 1), 4, 2, "DeviceGray", 8, "DCTDecode"),
            new("jpeg-rgb", Jpeg(4, 2, 3), 4, 2, "DeviceRGB", 8, "DCTDecode"),
            new("jpeg-cmyk", Jpeg(4, 2, 4), 4, 2, "DeviceCMYK", 8, "DCTDecode"),

            // BMP: row order, depth, palette.
            new("bmp-24", Bmp(2, 1, 24, [0, 0, 255, 0, 255, 0, 0, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00"),
            new("bmp-24-two-rows", Bmp(2, 2, 24, [0, 0, 255, 0, 255, 0, 0, 0, 255, 0, 0, 0, 0, 0, 0, 0]), 2, 2, "DeviceRGB", 8, "FlateDecode", "0000FF000000FF000000FF00"),
            new("bmp-24-top-down", Bmp(2, -2, 24, [0, 0, 255, 0, 255, 0, 0, 0, 255, 0, 0, 0, 0, 0, 0, 0]), 2, 2, "DeviceRGB", 8, "FlateDecode", "FF000000FF000000FF000000"),
            new("bmp-32", Bmp(2, 1, 32, [0, 0, 255, 0, 0, 255, 0, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00"),
            new("bmp-8", Bmp(2, 1, 8, [0, 1, 0, 0], [255, 0, 0, 0, 0, 255, 0, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "0000FF00FF00"),

            // GIF: an opaque frame, and a frame whose Graphic Control Extension names a transparent index.
            new("gif-opaque", Gif(null, [255, 0, 0, 0, 0, 255]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF00000000FF"),
            new("gif-transparent", Gif(1, [255, 0, 0, 0, 0, 255]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF00000000FF", 8, "FF00"),

            // TIFF: photometric, depth, alpha, palette.
            new("tiff-grey8", Tiff(true, BaseTags(2, 1, 8, 1, 1), [0x10, 0xF0]), 2, 1, "DeviceGray", 8, "FlateDecode", "10F0"),
            new("tiff-white-is-zero", Tiff(true, BaseTags(2, 1, 8, 0, 1), [0x10, 0xF0]), 2, 1, "DeviceGray", 8, "FlateDecode", "EF0F"),
            new("tiff-grey16", Tiff(false, BaseTags(2, 1, 16, 1, 1), [0x12, 0x34, 0xAB, 0xCD]), 2, 1, "DeviceGray", 16, "FlateDecode", "1234ABCD"),
            new("tiff-rgb8", Tiff(true, BaseTags(2, 1, 8, 2, 3), [255, 0, 0, 0, 255, 0]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00"),
            new("tiff-rgba8", Tiff(true, [.. BaseTags(2, 1, 8, 2, 4), Short(338, 2)], [255, 0, 0, 128, 0, 255, 0, 255]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00", 8, "80FF"),
            new("tiff-rgba16", Tiff(false, [.. BaseTags(1, 1, 16, 2, 4), Short(338, 2)], [0x12, 0x34, 0x56, 0x78, 0x9A, 0xBC, 0x80, 0x00]), 1, 1, "DeviceRGB", 16, "FlateDecode", "123456789ABC", 16, "8000"),
            new("tiff-palette8", Tiff(true, [.. BaseTags(2, 1, 8, 3, 1), Short(320, RedGreenMap())], [0, 1]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00"),
            new("tiff-first-of-two-pages", Tiff(true, BaseTags(2, 1, 8, 1, 1), [0x10, 0xF0], secondImage: true), 2, 1, "DeviceGray", 8, "FlateDecode", "10F0"),
            new("tiff-group4", Tiff(true, BaseTags(8, 8, 1, 0, 1, 4), [0xFF]), 8, 8, "DeviceGray", 1, "CCITTFaxDecode"),
            new("tiff-group3", Tiff(true, BaseTags(8, 8, 1, 0, 1, 3), [0xFF]), 8, 8, "DeviceGray", 1, "CCITTFaxDecode"),

            // JBIG2 and JPEG 2000 pass through.
            new("jbig2", Jbig2(16, 16), 16, 16, "DeviceGray", 1, "JBIG2Decode"),
            new("jpx-3-channels", JpxCodestream(16, 16, 3), 16, 16, "DeviceRGB", 8, "JPXDecode"),
            new("jpx-1-channel", JpxCodestream(16, 16, 1), 16, 16, "DeviceGray", 8, "JPXDecode"),
            new("jpx-4-channels", JpxCodestream(16, 16, 4), 16, 16, "DeviceCMYK", 8, "JPXDecode"),
            new("jpx-16-bit", JpxCodestream(16, 16, 3, 15), 16, 16, "DeviceRGB", 16, "JPXDecode"),
            new("jpx-12-bit", JpxCodestream(16, 16, 3, 11), 16, 16, "DeviceRGB", null, "JPXDecode"),
        };
        return kinds.ToDictionary(k => k.Name);
    }

    public static TheoryData<string> KindNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in KindTable.Keys)
            data.Add(name);
        return data;
    }

    public static TheoryData<string> AlphaKindNames()
    {
        var data = new TheoryData<string>();
        foreach (var k in KindTable.Values.Where(k => k.SMask is not null))
            data.Add(k.Name);
        return data;
    }

    public static TheoryData<string> ColourKeyKindNames()
    {
        var data = new TheoryData<string>();
        foreach (var k in KindTable.Values.Where(k => k.Mask is not null))
            data.Add(k.Name);
        return data;
    }

    public static TheoryData<PdfConformance> ClaimData()
    {
        var data = new TheoryData<PdfConformance>();
        foreach (var c in Claims)
            data.Add(c);
        return data;
    }

    public static TheoryData<PdfConformance> OracleClaimData()
    {
        var data = new TheoryData<PdfConformance>();
        foreach (var c in ClaimsWithAnOracle)
            data.Add(c);
        return data;
    }

    /// <summary>A document of <paramref name="claim"/> that holds one image of each of <paramref name="kinds"/>.</summary>
    private static byte[] ImageFile(PdfConformance claim, params Kind[] kinds)
    {
        var doc = NewDocument(claim);
        foreach (var k in kinds)
            doc.Add(new LayoutImage(Load(k)) { Width = 40, Height = 20, AltText = k.Name });
        return Save(doc);
    }

    private static PdfImageXObject Load(Kind k) => LayoutImage.FromBytes(k.Bytes).Image;

    private static ImageObject Written(byte[] file, int index = 0)
    {
        using var pdf = new Pdf(file);
        return ImageObjects(pdf)[index];
    }

    // ── ISO 32000-1 8.9.5, Table 89; ISO 32000-2 8.9.5, Table 87 ─────────────────────────────

    [Theory]
    [MemberData(nameof(KindNames))]
    public void Iso32000_1_8_9_5_EveryImageDictionaryHoldsTable89EntriesWithTheValuesTheDataImplies(string name)
    {
        var kind = KindTable[name];
        foreach (var claim in Claims)
        {
            var file = ImageFile(claim, kind);
            using var pdf = new Pdf(file);

            // The construct: exactly one image XObject, drawn once.
            var image = Assert.Single(ImageObjects(pdf));
            Assert.Equal("Image", image.Name("Subtype"));
            Assert.Equal("XObject", image.Name("Type"));

            // Table 89: Width and Height are integers and equal the samples of the source; the colour
            // space is a device name chosen for the number of components; BitsPerComponent is one of
            // 1, 2, 4, 8, 16 and is absent only for a JPX image.
            Assert.Equal(kind.Width, (int)image.Num("Width"));
            Assert.Equal(kind.Height, (int)image.Num("Height"));
            Assert.Equal(kind.ColorSpace, image.Name("ColorSpace"));
            if (kind.Bpc is { } bpc)
            {
                Assert.Equal(bpc, (int)image.Num("BitsPerComponent"));
                Assert.Contains(bpc, new[] { 1, 2, 4, 8, 16 });
            }
            else
            {
                Assert.Null(image.Dict.Get(N("BitsPerComponent")));
                Assert.Equal("JPXDecode", kind.Filter);
            }

            // 8.9.5.1 and 19005-2 6.2.8: no key outside the ones a loader sets, so no Interpolate, Alternates,
            // OPI, Decode, Intent or ImageMask, and the keys that never appear for a loader's output stay absent.
            string[] allowed =
                ["BitsPerComponent", "ColorSpace", "DecodeParms", "Filter", "Height", "Length", "Mask", "SMask",
                    "Subtype", "Type", "Width"];
            Assert.Empty(Keys(image.Dict).Except(allowed));
            foreach (var absent in new[] { "Interpolate", "Alternates", "OPI", "Decode", "Intent", "ImageMask", "SMaskInData",
                         "OC", "Metadata" })
                Assert.Null(image.Dict.Get(N(absent)));

            // The filter is the one the data needs, and it is a Table 6 filter other than LZWDecode.
            Assert.Equal(kind.Filter, image.Name("Filter"));
            Assert.Contains(kind.Filter, new[]
            {
                "FlateDecode", "DCTDecode", "CCITTFaxDecode", "JBIG2Decode", "JPXDecode",
            });

            // 8.9.3: each row starts on a byte boundary, components interleave, so a Flate image holds
            // ceil(width * bits * components / 8) * height bytes.
            if (kind.Filter == "FlateDecode")
            {
                var components = kind.ColorSpace switch { "DeviceGray" => 1, "DeviceRGB" => 3, _ => 4 };
                var rowBytes = ((kind.Width * kind.Bpc!.Value * components) + 7) / 8;
                Assert.Equal(rowBytes * kind.Height, image.Decoded.Length);
            }

            // The samples are the ones the source holds, top row first (8.9.4).
            if (kind.Samples is not null)
                Assert.Equal(kind.Samples, Convert.ToHexString(image.Decoded));
        }
    }

    [Theory]
    [MemberData(nameof(KindNames))]
    public void Iso19005_2_6_1_7_1_TheLengthOfAnImageStreamIsTheNumberOfBytesBetweenItsKeywords(string name)
    {
        var kind = KindTable[name];
        var file = ImageFile(PdfConformance.PdfA2b, kind);
        using var pdf = new Pdf(file);
        var image = Assert.Single(ImageObjects(pdf));

        // The construct: the stream keyword, then the body, then an end of line and endstream.
        var length = (int)image.Num("Length");
        Assert.Equal(length, image.Raw.Length);
        var text = Encoding.Latin1.GetString(file);
        var after = text.AsSpan(image.BodyOffset + length);
        Assert.True(after.StartsWith("\nendstream") || after.StartsWith("\r\nendstream"),
            $"the bytes after the body are not an end of line and endstream: {after[..14].ToString()}");

        // A stream dictionary has no F, FFilter or FDecodeParms.
        foreach (var key in new[] { "F", "FFilter", "FDecodeParms" })
            Assert.Null(image.Dict.Get(N(key)));
    }

    // ── 7.4.4, 7.4.6, 7.4.7, 7.4.8, 7.4.9: what each filter delivers ───────────────────────────

    [Fact]
    public void Iso32000_1_7_4_6_ACcittImageNamesItsColumnsAndRowsAndKeepsTheDefaultPolarity()
    {
        foreach (var (name, k) in new[] { ("tiff-group4", -1), ("tiff-group3", 0) })
        {
            var kind = KindTable[name];
            var image = Written(ImageFile(PdfConformance.None, kind));
            var parms = Assert.IsType<PdfDictionary>(image.Dict.Get(N("DecodeParms")));

            // Table 11: K below 0 is Group 4 and K of 0 is Group 3 one-dimensional; Columns is the width,
            // Rows the height; BlackIs1 is absent, so false, and 0 bits are black in the sample data.
            Assert.Equal(k, (int)Num(parms.Get(N("K"))));
            Assert.Equal(kind.Width, (int)Num(parms.Get(N("Columns"))));
            Assert.Equal(kind.Height, (int)Num(parms.Get(N("Rows"))));
            Assert.Null(parms.Get(N("BlackIs1")));

            // 8.9.5: a CCITT filter delivers 1-bit samples, so the image is DeviceGray at 1 bit per component.
            Assert.Equal("DeviceGray", image.Name("ColorSpace"));
            Assert.Equal(1, (int)image.Num("BitsPerComponent"));
            Assert.Equal([0xFF], image.Raw);
        }
    }

    [Fact]
    public void Iso32000_1_7_4_7_AJbig2ImageIsBitonalAndHoldsTheSegmentsOfTheSource()
    {
        var kind = KindTable["jbig2"];
        var image = Written(ImageFile(PdfConformance.PdfA2b, kind));

        // The construct: the body is the embedded organisation of the source's segments, passed through.
        Assert.Equal("JBIG2Decode", image.Name("Filter"));
        Assert.Equal(61, image.Raw.Length);

        // 7.4.7: bitonal only. The image is DeviceGray at one bit, with no Decode and no ImageMask, and a
        // file with no global segments has no DecodeParms.
        Assert.Equal("DeviceGray", image.Name("ColorSpace"));
        Assert.Equal(1, (int)image.Num("BitsPerComponent"));
        Assert.Null(image.Dict.Get(N("DecodeParms")));
        Assert.Null(image.Dict.Get(N("Decode")));
    }

    [Fact(Skip = "Gap #621: a JBIG2 page whose segments are associated with page 2 is written with that association, " +
        "and a PDF image XObject may use page 1 only (ISO 32000-2, 7.4.7).")]
    public void Iso32000_2_7_4_7_AJbig2ImageStreamAssociatesItsSegmentsWithPageOne()
    {
        var image = Written(ImageFile(PdfConformance.PdfA2b, new Kind("jbig2-page-two", Jbig2(16, 16, page: 2), 16, 16,
            "DeviceGray", 1, "JBIG2Decode")));
        Assert.DoesNotContain(2, ReadPageAssociations(image.Raw));
    }

    private static byte[] Jbig2Segment(int number, int type, int page, byte[] data)
    {
        var header = new byte[11];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, number);
        header[4] = (byte)type;
        header[6] = (byte)page;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(7), data.Length);
        return [.. header, .. data];
    }

    /// <summary>The page association of each segment of an embedded-organisation JBIG2 body (T.88, 7.2).</summary>
    private static List<int> ReadPageAssociations(byte[] body)
    {
        var pages = new List<int>();
        var at = 0;
        // The embedded form has no file header; the body begins with the first segment header.
        if (body.Length > 8 && body[0] == 0x97 && body[1] == 0x4A)
            at = 8;
        while (at + 11 <= body.Length)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(body.AsSpan(at + 7));
            pages.Add(body[at + 6]);
            at += 11 + length;
        }

        return pages;
    }

    [Theory]
    [InlineData("jpeg-grey", 1)]
    [InlineData("jpeg-rgb", 3)]
    [InlineData("jpeg-cmyk", 4)]
    public void Iso32000_1_7_4_8_AJpegPassesThroughAsDctDecodeWithTheColourSpaceItsFrameHeaderImplies(string name,
        int components)
    {
        var kind = KindTable[name];
        var image = Written(ImageFile(PdfConformance.None, kind));

        // The construct: the body is the source, byte for byte, behind the DCTDecode name.
        Assert.Equal("DCTDecode", image.Name("Filter"));
        Assert.Equal(kind.Bytes, image.Raw);

        // 7.4.8 and 8.9.5: DCTDecode delivers 8-bit samples; one, three or four components are Gray, RGB and
        // CMYK, and the dictionary has no Decode and no DecodeParms (no ColorTransform).
        Assert.Equal(8, (int)image.Num("BitsPerComponent"));
        Assert.Equal(components switch { 1 => "DeviceGray", 3 => "DeviceRGB", _ => "DeviceCMYK" },
            image.Name("ColorSpace"));
        Assert.Null(image.Dict.Get(N("Decode")));
        Assert.Null(image.Dict.Get(N("DecodeParms")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(6)]
    public void Iso32000_2_7_4_8_ADctImageOfAnotherComponentCountIsRefused(int components)
    {
        var e = Assert.Throws<InvalidDataException>(() => JpegImageLoader.Load(Jpeg(4, 2, components)));
        Assert.Contains($"{components} components", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(Jpeg(4, 2, components)));
    }

    [Theory]
    [InlineData(0xC0, 12)]
    [InlineData(0xC1, 12)]
    [InlineData(0xC2, 12)]
    [InlineData(0xC1, 16)]
    [InlineData(0xC1, 4)]
    public void Iso32000_1_Table89_AJpegOfAPrecisionOtherThanEightIsRefused(int marker, int precision)
    {
        var bytes = Jpeg(4, 2, 3);
        bytes[3] = (byte)marker;
        bytes[6] = (byte)precision;
        var e = Assert.Throws<InvalidDataException>(() => JpegImageLoader.Load(bytes));
        Assert.Contains($"precision {precision}", e.Message);
    }

    [Theory]
    [InlineData(0xC3)]
    [InlineData(0xC5)]
    [InlineData(0xC6)]
    [InlineData(0xC7)]
    [InlineData(0xC9)]
    [InlineData(0xCA)]
    [InlineData(0xCB)]
    [InlineData(0xCD)]
    [InlineData(0xCE)]
    [InlineData(0xCF)]
    public void Iso32000_2_7_4_8_AJpegOfAFrameTypeTheFilterDoesNotDecodeIsNotWrittenAsDctDecode(int marker)
    {
        // ISO 32000-2, 7.4.8, describes the filter as decoding the JPEG baseline format. SOF0 to SOF2 are kept
        // (the next test and the progressive test); every other start-of-frame marker is refused.
        var bytes = Jpeg(4, 2, 3);
        bytes[3] = (byte)marker;
        var e = Assert.Throws<InvalidDataException>(() => JpegImageLoader.Load(bytes));
        Assert.Contains($"SOF{marker - 0xC0}", e.Message);
    }

    [Theory]
    [InlineData(0xC0, 1)]
    [InlineData(0xC0, 3)]
    [InlineData(0xC0, 4)]
    [InlineData(0xC1, 1)]
    [InlineData(0xC1, 3)]
    [InlineData(0xC1, 4)]
    [InlineData(0xC2, 1)]
    [InlineData(0xC2, 3)]
    [InlineData(0xC2, 4)]
    public void Iso32000_2_7_4_8_AJpegOfAnAcceptedFrameWithOneThreeOrFourComponentsIsPassedThroughByteForByte(int marker,
        int components)
    {
        var bytes = Jpeg(4, 2, components);
        bytes[3] = (byte)marker;
        var space = components switch { 1 => "DeviceGray", 3 => "DeviceRGB", _ => "DeviceCMYK" };
        var image = Written(ImageFile(PdfConformance.PdfA2b, new Kind("jpeg-accepted", bytes, 4, 2, space, 8, "DCTDecode")));
        Assert.Equal(bytes, image.Raw);
        Assert.Equal(space, image.Name("ColorSpace"));
    }

    [Fact]
    public void Iso32000_2_7_4_8_AProgressiveJpegIsAcceptedBecauseTheFilterDecodesIt()
    {
        var bytes = Jpeg(4, 2, 3);
        bytes[3] = 0xC2;
        var image = Written(ImageFile(PdfConformance.None, new Kind("jpeg-progressive", bytes, 4, 2, "DeviceRGB", 8,
            "DCTDecode")));
        Assert.Equal(bytes, image.Raw);
    }

    [Theory]
    [InlineData("jpx-3-channels", 3, 8, 16)]
    [InlineData("jpx-1-channel", 1, 8, 17)]
    [InlineData("jpx-4-channels", 4, 8, 12)]
    [InlineData("jpx-16-bit", 3, 16, 16)]
    [InlineData("jpx-12-bit", 3, 12, 16)]
    public void Iso19005_2_6_2_8_3_AJpxImageIsAJp2FileWithOneColourSpecificationOfAnAllowedMethod(string name,
        int channels, int depth, int enumeratedColourSpace)
    {
        var kind = KindTable[name];
        var image = Written(ImageFile(PdfConformance.PdfA2b, kind));

        // The construct: a JP2 file, which starts with the signature box, then ftyp, jp2h and jp2c.
        Assert.Equal("JPXDecode", image.Name("Filter"));
        var boxes = Jp2Boxes(image.Raw);
        Assert.Equal(["jP  ", "ftyp", "jp2h", "jp2c"], boxes.Select(b => b.Type).ToArray());

        // 6.2.8.3: one, three or four colour channels; one colr box with a METH of 1, 2 or 3 and, for METH 1, an
        // enumerated space other than CIEJab (19); a bit depth of 1 to 38 in the ihdr box that is the same for
        // every channel.
        var header = Jp2Boxes(boxes[2].Payload);
        Assert.Equal(["ihdr", "colr"], header.Select(b => b.Type).ToArray());
        var ihdr = header[0].Payload;
        Assert.Equal(channels, (ihdr[8] << 8) | ihdr[9]);
        Assert.Equal(depth, (ihdr[10] & 0x7F) + 1);
        var colr = header[1].Payload;
        Assert.Equal(1, colr[0]);
        Assert.Equal(enumeratedColourSpace, (colr[3] << 24) | (colr[4] << 16) | (colr[5] << 8) | colr[6]);
        Assert.NotEqual(19, enumeratedColourSpace);

        // Table 89: BitsPerComponent is optional for JPXDecode; it is written when it is one of 1, 2, 4, 8, 16 and
        // left out otherwise, which is what 19005-2 6.2.8-4 needs for a 12-bit image.
        if (depth is 1 or 2 or 4 or 8 or 16)
            Assert.Equal(depth, (int)image.Num("BitsPerComponent"));
        else
            Assert.Null(image.Dict.Get(N("BitsPerComponent")));
    }

    [Fact]
    public void Iso32000_2_7_4_9_TheJpxCodestreamIsTheSourceByteForByte()
    {
        var kind = KindTable["jpx-3-channels"];
        var image = Written(ImageFile(PdfConformance.None, kind));
        var codestream = Jp2Boxes(image.Raw).Single(b => b.Type == "jp2c").Payload;
        Assert.Equal(kind.Bytes, codestream);
    }

    private sealed record Box(string Type, byte[] Payload);

    private static List<Box> Jp2Boxes(byte[] data)
    {
        var boxes = new List<Box>();
        var at = 0;
        while (at + 8 <= data.Length)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(at));
            Assert.True(length >= 8 && at + length <= data.Length, "a box of a JP2 file has its length inside the file");
            boxes.Add(new Box(Encoding.Latin1.GetString(data, at + 4, 4), data[(at + 8)..(at + length)]));
            at += length;
        }

        Assert.Equal(data.Length, at);
        return boxes;
    }

    // ── 8.9.5.1, Table 89 and 11.6.5.3, Table 145: the soft mask of an alpha channel ──────────────

    [Theory]
    [MemberData(nameof(AlphaKindNames))]
    public void Iso32000_1_11_6_5_3_ASoftMaskIsAnImageOfItsOwnThatTable145Allows(string name)
    {
        var kind = KindTable[name];
        foreach (var claim in Claims)
        {
            using var pdf = new Pdf(ImageFile(claim, kind));
            var image = Assert.Single(ImageObjects(pdf));

            // The construct: an SMask entry that is an indirect reference to a second image XObject.
            Assert.IsType<PdfIndirectReference>(image.Dict.Get(N("SMask")));
            var mask = Assert.IsType<ImageObject>(image.SoftMask);
            Assert.Equal("Image", mask.Name("Subtype"));

            // Table 145: Type XObject, Subtype Image, ColorSpace DeviceGray, BitsPerComponent given, no
            // ImageMask, no Mask, no SMask. Without Matte its size is independent; the loaders write the
            // image's own size. The alpha samples are what the source holds.
            Assert.Equal("XObject", mask.Name("Type"));
            Assert.Equal("DeviceGray", mask.Name("ColorSpace"));
            Assert.Equal(kind.SMaskBpc, (int)mask.Num("BitsPerComponent"));
            Assert.Contains(kind.SMaskBpc, new[] { 8, 16 });
            Assert.Equal(kind.Width, (int)mask.Num("Width"));
            Assert.Equal(kind.Height, (int)mask.Num("Height"));
            foreach (var absent in new[] { "ImageMask", "Mask", "SMask", "Matte", "Decode", "Interpolate", "Alternates" })
                Assert.Null(mask.Dict.Get(N(absent)));
            Assert.Equal(kind.SMask, Convert.ToHexString(mask.Decoded));

            // Table 89: SMask overrides Mask, and a loader never writes both.
            Assert.Null(image.Dict.Get(N("Mask")));
            Assert.Null(image.Dict.Get(N("SMaskInData")));

            // The soft mask is its own object and is not drawn.
            Assert.NotEqual(image.ObjectNumber, mask.ObjectNumber);
            Assert.Single(PlacedImages(pdf.Page(0)));
        }
    }

    [Fact]
    public void Iso32000_1_11_6_5_3_AnImageWithNoNonOpaqueAlphaHasNoSoftMask()
    {
        // A BMP and a 32-bit BMP carry no alpha, an RGBA TIFF whose alpha is 255 everywhere has none to write.
        var opaque = new Kind("tiff-opaque-alpha", Tiff(true, [.. BaseTags(2, 1, 8, 2, 4), Short(338, 2)],
            [255, 0, 0, 255, 0, 255, 0, 255]), 2, 1, "DeviceRGB", 8, "FlateDecode", "FF000000FF00");
        var image = Written(ImageFile(PdfConformance.PdfA2b, opaque));
        Assert.Null(image.Dict.Get(N("SMask")));
        Assert.Null(image.SoftMask);
    }

    // ── 8.9.6.4: colour key masking ──────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(ColourKeyKindNames))]
    public void Iso32000_1_8_9_6_4_AColourKeyIsPairsOfIntegersInsideTheSampleRangeAndNamesAStoredSample(string name)
    {
        var kind = KindTable[name];
        var image = Written(ImageFile(PdfConformance.PdfA2b, kind));

        // The construct: a Mask array and no SMask.
        var mask = Assert.IsType<PdfArray>(image.Dict.Get(N("Mask")));
        Assert.Null(image.Dict.Get(N("SMask")));

        // 2n integers, n the number of components, each from 0 to 2^BitsPerComponent - 1 and min not above max.
        var components = kind.ColorSpace == "DeviceGray" ? 1 : 3;
        var values = mask.Items().Select(v => (int)Num(v)).ToArray();
        Assert.Equal(2 * components, values.Length);
        Assert.All(values, v => Assert.InRange(v, 0, (1 << kind.Bpc!.Value) - 1));
        for (var c = 0; c < components; c++)
            Assert.True(values[2 * c] <= values[(2 * c) + 1]);
        Assert.Equal(kind.Mask, values);

        // The range is of values before decoding, so the colour the source marked transparent must be the
        // sample a pixel of the written data holds, and the pixel the source kept must not match.
        var samples = image.Decoded;
        bool Masked(int pixel) => Enumerable.Range(0, components).All(c =>
            samples[(pixel * components) + c] >= values[2 * c] && samples[(pixel * components) + c] <= values[(2 * c) + 1]);
        Assert.Equal([true, false], [Masked(0), Masked(1)]);
    }

    // ── 8.9.4 and 8.9.3: samples are written top row first, whatever the source's order ──────────

    [Fact]
    public void Iso32000_1_8_9_4_ABottomUpAndATopDownBmpAreWrittenTopRowFirst()
    {
        // The same two rows stored in the two orders of a BMP give the same picture, top row first.
        var bottomUp = Written(ImageFile(PdfConformance.None, KindTable["bmp-24-two-rows"]));
        var topDown = Written(ImageFile(PdfConformance.None, KindTable["bmp-24-top-down"]));
        var topRow = Convert.FromHexString("0000FF000000");
        var bottomRow = Convert.FromHexString("FF0000" + "00FF00");
        // Stored rows: A = red, green and B = blue, black. A bottom-up file stores the bottom row first.
        Assert.Equal([.. topRow, .. bottomRow], bottomUp.Decoded);
        Assert.Equal(Convert.FromHexString("FF000000FF00" + "0000FF000000"), topDown.Decoded);
    }

    // ── Options the factories pass on: bit depth and the GIF logical screen ──────────────────────

    [Theory]
    [InlineData("png-rgba16")]
    [InlineData("tiff-rgba16")]
    public void Iso32000_1_8_9_5_ReducingToEightBitsWritesEightBitSamplesAndAnEightBitSoftMask(string name)
    {
        var kind = KindTable[name];
        var image = LayoutImage.FromBytes(kind.Bytes, new ImageLoadOptions { BitDepth = ImageBitDepth.ReduceToEight });
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Add(new LayoutImage(image.Image) { Width = 40, Height = 20 });
        var written = Written(Save(doc));

        // The construct: the same source as the 16-bit kind, now at 8 bits for the colour and for the alpha.
        Assert.Equal(8, (int)written.Num("BitsPerComponent"));
        var mask = Assert.IsType<ImageObject>(written.SoftMask);
        Assert.Equal(8, (int)mask.Num("BitsPerComponent"));

        // The high byte of each sample is kept.
        Assert.Equal("12569A", Convert.ToHexString(written.Decoded));
        Assert.Equal("80", Convert.ToHexString(mask.Decoded));
    }

    [Fact]
    public void Iso32000_1_11_6_5_3_AGifPlacedOnItsLogicalScreenIsTransparentWhereTheFrameIsNot()
    {
        var bytes = Gif(null, [255, 0, 0, 0, 0, 255], screenWidth: 4, screenHeight: 3, left: 1, top: 1);
        var placed = LayoutImage.FromBytes(bytes, new GifLoadOptions { PlaceOnLogicalScreen = true });
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Add(new LayoutImage(placed.Image) { Width = 40, Height = 30 });
        var image = Written(Save(doc));

        // The construct: the image is as large as the screen and has a soft mask the frame did not need.
        Assert.Equal((4, 3), ((int)image.Num("Width"), (int)image.Num("Height")));
        var mask = Assert.IsType<ImageObject>(image.SoftMask);
        Assert.Equal((4, 3), ((int)mask.Num("Width"), (int)mask.Num("Height")));

        // Alpha is 255 over the two pixels of the frame, at (1,1) and (2,1), and 0 elsewhere, and the frame's
        // colours are at those pixels.
        Assert.Equal("00000000" + "00FFFF00" + "00000000", Convert.ToHexString(mask.Decoded));
        Assert.Equal("FF0000" + "0000FF", Convert.ToHexString(image.Decoded[(((1 * 4) + 1) * 3)..(((1 * 4) + 3) * 3)]));

        // Without the option the frame is returned at its own size and the position is not applied (documented).
        var own = Written(ImageFile(PdfConformance.PdfA2b, new Kind("gif-own", bytes, 2, 1, "DeviceRGB", 8, "FlateDecode")));
        Assert.Equal((2, 1), ((int)own.Num("Width"), (int)own.Num("Height")));
        Assert.Null(own.SoftMask);
    }

    [Fact]
    public void Iso32000_2_7_5_2_TheHeaderNamesAVersionThatHasEveryFeatureTheImagesUse()
    {
        // 16-bit samples and JPX are PDF 1.5, soft masks 1.4, colour key masks 1.3, JBIG2 1.4. A file with no claim
        // is written as PDF 2.0 and a file with a claim as PDF 1.7, which is what PDF/A-2 builds on.
        var kinds = new[] { "png-rgba16", "jpx-3-channels", "jbig2", "png-grey-key8" }.Select(n => KindTable[n]).ToArray();
        foreach (var claim in ConformanceAuditG2Support.Claims)
        {
            var file = ImageFile(claim, kinds);
            Assert.StartsWith(claim == PdfConformance.None ? "%PDF-2.0" : "%PDF-1.7", Encoding.Latin1.GetString(file));
        }
    }

    // ── Gaps found by this audit: the current output, and the output the clause needs ─────────────

    [Fact]
    public void Iso32000_2_7_4_7_PinsTodayAJbig2PageKeepsTheAssociationItsSourceGaveIt()
    {
        var image = Written(ImageFile(PdfConformance.None, new Kind("jbig2-page-two", Jbig2(16, 16, page: 2), 16, 16,
            "DeviceGray", 1, "JBIG2Decode")));
        Assert.Contains(2, ReadPageAssociations(image.Raw));
    }

    private static byte[] AssociatedAlphaTiff() => Tiff(true,
        [.. BaseTags(2, 1, 8, 2, 4), Short(338, 1)],
        [128, 0, 0, 128, 0, 128, 0, 255]);

    [Fact]
    public void Iso32000_1_11_6_5_3_AnAssociatedAlphaTiffHasAMatteOfBlack()
    {
        var image = Written(ImageFile(PdfConformance.None, new Kind("tiff-associated", AssociatedAlphaTiff(), 2, 1,
            "DeviceRGB", 8, "FlateDecode")));

        // Associated alpha is the preblend formula with a black matte, so the samples stay and Matte is [0 0 0].
        var matte = Assert.IsType<PdfArray>(image.SoftMask!.Dict.Get(N("Matte")));
        Assert.Equal([0.0, 0.0, 0.0], matte.Items().Select(Num).ToArray());
        Assert.Equal("800000" + "008000", Convert.ToHexString(image.Decoded));
        Assert.Equal("80FF", Convert.ToHexString(image.SoftMask.Decoded));
    }

    [Theory]
    [InlineData(ImageBitDepth.Preserve)]
    [InlineData(ImageBitDepth.ReduceToEight)]
    public void Iso32000_1_11_6_5_3_ASixteenBitAssociatedAlphaTiffHasAMatteOfBlackAtEitherDepth(ImageBitDepth depth)
    {
        // The matte is a colour component value, so it does not depend on the depth the alpha is written at.
        var tiff = Tiff(false, [.. BaseTags(1, 1, 16, 2, 4), Short(338, 1)],
            [0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80, 0x00]);
        var loaded = TiffImageLoader.Load(tiff, new ImageLoadOptions { BitDepth = depth });
        var sMask = Assert.IsType<PdfStream>(loaded.SMask);
        var matte = Assert.IsType<PdfArray>(sMask.Dictionary.Get(N("Matte")));
        Assert.Equal([0.0, 0.0, 0.0], matte.Items().Select(Num).ToArray());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0)]
    public void Iso32000_1_11_6_5_3_AnUnassociatedOrUnspecifiedAlphaTiffHasNoMatte(int extraSamples)
    {
        // ExtraSamples 2 is straight alpha and 0 says nothing, so the samples are not pre-blended.
        var tiff = Tiff(true, [.. BaseTags(2, 1, 8, 2, 4), Short(338, (uint)extraSamples)], [255, 0, 0, 128, 0, 255, 0, 255]);
        var sMask = Assert.IsType<PdfStream>(TiffImageLoader.Load(tiff).SMask);
        Assert.Null(sMask.Dictionary.Get(N("Matte")));
    }

    [Fact]
    public void Iso32000_1_11_6_5_3_AnAssociatedAlphaTiffWithOpaqueAlphaHasNoSoftMaskAndNoMatte()
    {
        var tiff = Tiff(true, [.. BaseTags(2, 1, 8, 2, 4), Short(338, 1)], [255, 0, 0, 255, 0, 255, 0, 255]);
        Assert.Null(TiffImageLoader.Load(tiff).SMask);
    }

    [Fact]
    public void Iso32000_1_8_9_4_PinsTodayATiffOrientationOfThreeIsIgnored()
    {
        var image = Written(ImageFile(PdfConformance.None, new Kind("tiff-rotated", Tiff(true,
            [.. BaseTags(2, 1, 8, 1, 1), Short(274, 3)], [0x10, 0xF0]), 2, 1, "DeviceGray", 8, "FlateDecode")));
        Assert.Equal("10F0", Convert.ToHexString(image.Decoded));
    }

    [Fact(Skip = "Gap #769: TiffImageLoader ignores the Orientation tag, so a file stored rotated or mirrored is " +
        "written in its storage order and shows the wrong way up (TIFF 6.0, section 8, tag 274).")]
    public void Tiff6_0_8_TheOrientationTagTurnsTheImageSoItsRowZeroIsOnTheSideTheTagNames()
    {
        // Orientation 3: row 0 is at the bottom and column 0 on the right, so the stored pixels 10 F0 read F0 10.
        var image = Written(ImageFile(PdfConformance.None, new Kind("tiff-rotated", Tiff(true,
            [.. BaseTags(2, 1, 8, 1, 1), Short(274, 3)], [0x10, 0xF0]), 2, 1, "DeviceGray", 8, "FlateDecode")));
        Assert.Equal("F010", Convert.ToHexString(image.Decoded));
    }

    // ── JPEG 2000: the colour specification of the file against the colour space of the dictionary ───

    /// <summary>A JP2 file of <paramref name="codestream"/> whose colr box is METH 1 with the enumerated space.</summary>
    private static byte[] Jp2File(byte[] codestream, int channels, int? enumeratedColourSpace, byte[]? bpcc = null,
        bool icc = false, int? extraEnumerated = null, bool noJp2h = false, (int Method, int Value)[]? boxes = null,
        bool palette = false, (int Cn, int Typ, int Asoc)[]? cdef = null, bool cmapOnly = false, bool pclrOnly = false,
        byte[][]? rawColr = null, bool noIhdr = false)
    {
        static byte[] BoxOf(string type, byte[] payload)
        {
            var box = new byte[8 + payload.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
            Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
            payload.CopyTo(box, 8);
            return box;
        }

        var ihdr = new byte[14];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, 16);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), 16);
        ihdr[8] = (byte)(channels >> 8);
        ihdr[9] = (byte)channels;
        ihdr[10] = (byte)(bpcc is null ? 7 : 0xFF);
        ihdr[11] = 7;
        static byte[] Enumerated(int value)
        {
            var colr = new byte[7];
            colr[0] = 1;
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(colr.AsSpan(3), value);
            return BoxOf("colr", colr);
        }

        // The colour specifications in file order: the enumerated one, a second enumerated one, an ICC profile (METH 2;
        // only its presence is read, so the profile bytes are zeros).
        byte[] colours =
        [
            .. enumeratedColourSpace is { } e ? Enumerated(e) : [],
            .. extraEnumerated is { } x ? Enumerated(x) : [],
            .. icc ? BoxOf("colr", [2, 0, 0, .. new byte[16]]) : [],
            // Any colour specifications in file order: METH 1 with the value as the enumerated space, METH 2 and 3 an
            // ICC profile of zeros, METH 4 a vendor colour.
            .. (boxes ?? []).SelectMany(b => b.Method == 1 ? Enumerated(b.Value)
                : BoxOf("colr", [(byte)b.Method, 0, 0, .. new byte[16]])),
            // A palette box and a component mapping box; their content is not read, only that they exist.
            .. palette ? (byte[])[.. BoxOf("pclr", new byte[8]), .. BoxOf("cmap", new byte[4])] : [],
            .. pclrOnly ? BoxOf("pclr", new byte[8]) : [],
            .. cmapOnly ? BoxOf("cmap", new byte[4]) : [],
            // colr boxes with the payload as given, for the ones too short or of a method the loader does not read.
            .. (rawColr ?? []).SelectMany(payload => BoxOf("colr", payload)),
            // A channel definition: N(2), then Cn(2) Typ(2) Asoc(2) for each entry.
            .. cdef is null ? [] : BoxOf("cdef", [(byte)(cdef.Length >> 8), (byte)cdef.Length,
                .. cdef.SelectMany(e => (byte[])[(byte)(e.Cn >> 8), (byte)e.Cn, (byte)(e.Typ >> 8), (byte)e.Typ,
                    (byte)(e.Asoc >> 8), (byte)e.Asoc])]),
        ];
        byte[] depths = bpcc is null ? [] : BoxOf("bpcc", bpcc);
        byte[] header = noJp2h ? [] : BoxOf("jp2h", [.. noIhdr ? [] : BoxOf("ihdr", ihdr), .. depths, .. colours]);
        return
        [
            0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A,
            .. BoxOf("ftyp", [.. "jp2 "u8, 0, 0, 0, 0, .. "jp2 "u8]),
            .. header,
            .. BoxOf("jp2c", codestream),
        ];
    }

    [Theory]
    [InlineData(18)]
    [InlineData(20)]
    [InlineData(21)]
    [InlineData(24)]
    public void Iso32000_2_7_4_9_AJp2ColourSpecificationThatIsNotADeviceSpaceIsNotOverriddenByADeviceName(int enumerated)
    {
        // Enumerated colour space 18 is sYCC; Table 87 says a ColorSpace that is present replaces the colour
        // specification of the file, so ColorSpace is left out and the colr box decides.
        var bytes = Jp2File(JpxCodestream(16, 16, 3), 3, enumerated);
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2-other", bytes, 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Null(image.Dict.Get(N("ColorSpace")));
        Assert.Equal("JPXDecode", image.Name("Filter"));
        var colr = Jp2Boxes(Jp2Boxes(image.Raw).Single(b => b.Type == "jp2h").Payload).Single(b => b.Type == "colr").Payload;
        Assert.Equal(enumerated, colr[6]);
        Assert.Equal(JpxCodestream(16, 16, 3), Jp2Boxes(image.Raw).Single(b => b.Type == "jp2c").Payload);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2OfSyccWithNoColorSpaceInTheDictionaryPassesVeraPdfUnderPdfA2b()
    {
        var bytes = Jp2File(JpxCodestream(16, 16, 3), 3, 18);
        var file = ImageFile(PdfConformance.PdfA2b, new Kind("jp2-sycc", bytes, 16, 16, "DeviceRGB", 8, "JPXDecode"));
        Assert.Null(Written(file).Dict.Get(N("ColorSpace")));
        Assert.Empty(VeraFailures("2b", file));
    }

    [Theory]
    [InlineData(16, "DeviceRGB", 3)]
    [InlineData(17, "DeviceGray", 1)]
    [InlineData(12, "DeviceCMYK", 4)]
    public void Iso32000_2_7_4_9_AJp2OfADeviceColourSpaceKeepsItsDeviceName(int enumerated, string name, int channels)
    {
        var bytes = Jp2File(JpxCodestream(16, 16, channels), channels, enumerated);
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2-device", bytes, 16, 16, name, 8, "JPXDecode")));
        Assert.Equal(name, image.Name("ColorSpace"));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2WithAnIccProfileThatPassesTheHeaderCheckAndNoEnumeratedColourSpaceHasNoColorSpace()
    {
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2-icc", Jp2File(JpxCodestream(16, 16, 3), 3, null,
            rawColr: [IccColr("RGB ")]), 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Null(image.Dict.Get(N("ColorSpace")));
        // A profile of 16 bytes has no header to check, and keeps the name.
        var damaged = Written(ImageFile(PdfConformance.None, new Kind("jp2-icc-short", Jp2File(JpxCodestream(16, 16, 3), 3, null,
            icc: true), 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Equal("DeviceRGB", damaged.Name("ColorSpace"));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2WithAnEnumeratedDeviceSpaceAmongItsColourSpecificationsKeepsTheDeviceName()
    {
        // sRGB first and sYCC second: a device specification is present, so the name this loader has always
        // written stays.
        var bytes = Jp2File(JpxCodestream(16, 16, 3), 3, 16, extraEnumerated: 18);
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2-two", bytes, 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Equal("DeviceRGB", image.Name("ColorSpace"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(16)]
    public void Iso19005_2_6_2_8_3_ABareCodestreamOfTwoFiveOrSixteenChannelsIsRefused(int channels)
    {
        // The loader describes a bare codestream to PDF by a colr box it writes, and no device space has two, five
        // or sixteen channels, so it refuses. ISO 32000-2, 7.4.9: the ordinary colour channels shall match the
        // components of the colour space.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(JpxCodestream(16, 16, channels)));
        Assert.Contains($"{channels} channels", e.Message);
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(JpxCodestream(16, 16, channels)));
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(JpxCodestream(16, 16, channels), channels,
            null, noJp2h: true)));
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJp2FileOfTwoChannelsBesideGreyscaleIsRefusedAndOneWithAGreyAndAnOpacityChannelIsWritten()
    {
        // Two channels and no cdef box are two colour channels, which DeviceGray does not take. A cdef box that marks
        // one of them as opacity makes the file valid: written as DeviceGray, and not reported (one colour channel).
        var bare = Jp2File(JpxCodestream(16, 16, 2), 2, 17);
        Assert.Throws<InvalidDataException>(() => ImageFile(PdfConformance.None,
            new Kind("jp2-2", bare, 16, 16, "DeviceGray", 8, "JPXDecode")));
        var kind = new Kind("jp2-2op", Jp2File(JpxCodestream(16, 16, 2), 2, 17, cdef: [(0, 0, 1), (1, 1, 1)]), 16, 16,
            "DeviceGray", 8, "JPXDecode");
        Assert.Equal("DeviceGray", Written(ImageFile(PdfConformance.None, kind)).Name("ColorSpace"));
    }

    /// <summary>A JP2 file of three channels beside two colr boxes of which none has an APPROX of 1.</summary>
    private static Kind ApproxKind() => new("jp2-approx", Jp2File(JpxCodestream(16, 16, 3), 3, null, boxes: [(2, 0), (1, 18)]),
        16, 16, "DeviceRGB", 8, "JPXDecode");

    /// <summary>
    /// A JP2 file of three channels with a colr box whose method is 7 and an sRGB box with an APPROX of 1, so that the
    /// method is the only finding and the file has an allowed colour specification.
    /// </summary>
    private static Kind MethodKind() => new("jp2-meth",
        Jp2File(JpxCodestream(16, 16, 3), 3, null, rawColr: [[7, 0, 0, 0, 0, 0, 0], [1, 0, 1, 0, 0, 0, 16]]), 16, 16,
        "DeviceRGB", 8, "JPXDecode");

    private static LayoutDocumentType DocumentWith(PdfConformance claim, Kind kind, string? alt = "scan")
    {
        var doc = NewDocument(claim);
        doc.Add(new LayoutImage(Load(kind)) { Width = 40, Height = 20, AltText = alt });
        return doc;
    }

    public static TheoryData<string, string> PdfAImagesNotAllowed() => new()
    {
        { "approx", "more than one colour specification and not exactly one of them has an APPROX of 1" },
        { "method", "colour specification whose method is not 1, 2 or 3" },
        { "depths", "colour channels of different bit depths" },
    };

    private static Kind PdfAImage(string which) => which switch
    {
        "approx" => ApproxKind(),
        "method" => MethodKind(),
        _ => DifferentDepthsKind(),
    };

    [Theory]
    [MemberData(nameof(PdfAImagesNotAllowed))]
    public void Iso19005_2_6_2_8_3_AJp2FileThatBreaksTheClauseIsWrittenAndReportedUnderAPdfAClaim(string which, string text)
    {
        // ISO 32000-2, 7.4.9, allows both inputs, so the Kernel loader keeps them and the Layout save reports them under
        // a PDF/A claim: the clause is 19005-2, 6.2.8.3, and the code is an error, so strict mode refuses the save.
        foreach (var claim in new[] { PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a })
        {
            using var doc = DocumentWith(claim, PdfAImage(which));
            var file = Save(doc);
            var item = Assert.Single(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
            Assert.Equal(LayoutDiagnosticSeverity.Error, item.Severity);
            Assert.Equal("ISO 19005-2:2011, 6.2.8.3", item.Clause);
            Assert.Equal(LayoutElementKind.Image, item.ElementKind);
            Assert.Equal(1, item.Count);
            Assert.Contains(text, item.Message);
            Assert.DoesNotContain("scan", item.Message);
            Assert.Contains("16 by 16 pixels", item.Message);

            // The file is written as the loader writes it, so the report is what stands between it and PDF/A.
            Assert.Equal("JPXDecode", Written(file).Name("Filter"));
        }

        using var strict = DocumentWith(PdfConformance.PdfA2b, PdfAImage(which));
        strict.StrictDiagnostics = true;
        var e = Assert.Throws<InvalidOperationException>(() => strict.Save(new MemoryStream()));
        Assert.Contains("JpxImageNotAllowedByPdfA", e.Message);
        Assert.Contains("ISO 19005-2", e.Message + string.Join("", strict.Diagnostics.Select(d => d.Clause)));
    }

    [Theory]
    [MemberData(nameof(PdfAImagesNotAllowed))]
    public void Iso19005_2_6_2_8_3_AJp2FileThatBreaksTheClauseIsNotReportedWithoutAPdfAClaim(string which, string text)
    {
        Assert.NotEmpty(text);
        foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfUA1 })
        {
            using var doc = DocumentWith(claim, PdfAImage(which));
            doc.StrictDiagnostics = true;
            Assert.NotEmpty(Save(doc));
            Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        }
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJp2FileOfOneThreeOrFourChannelsOfOneDepthIsNotReported()
    {
        foreach (var (channels, space) in new[] { (1, 17), (3, 16), (4, 12) })
        {
            var kind = new Kind("jp2-ok", Jp2File(JpxCodestream(16, 16, channels), channels, space), 16, 16, "DeviceRGB", 8,
                "JPXDecode");
            using var doc = DocumentWith(PdfConformance.PdfA2b, kind);
            Assert.NotEmpty(Save(doc));
            Assert.DoesNotContain(doc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
        }

        // A bpcc box whose channels all have one depth is not a difference.
        var same = new Kind("jp2-same", Jp2File(JpxCodestream(16, 16, 3, 7, 0, [8, 8, 8]), 3, 16, [7, 7, 7]), 16, 16,
            "DeviceRGB", 8, "JPXDecode");
        using var sameDoc = DocumentWith(PdfConformance.PdfA2b, same);
        Assert.NotEmpty(Save(sameDoc));
        Assert.DoesNotContain(sameDoc.Diagnostics, d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA);
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_AJp2FileWithAllThreeFindingsGivesOneItemForEach()
    {
        var kind = new Kind("jp2-all", Jp2File(JpxCodestream(16, 16, 3, 7, 0, [8, 8, 4]), 3, null, [7, 7, 3],
            rawColr: [[7, 0, 0, 0], [1, 0, 0, 0, 0, 0, 16]]), 16, 16, "DeviceRGB", 8, "JPXDecode");
        using var doc = DocumentWith(PdfConformance.PdfA2b, kind, alt: null);
        Save(doc);
        var items = doc.Diagnostics.Where(d => d.Code == LayoutDiagnosticCode.JpxImageNotAllowedByPdfA).ToArray();
        Assert.Equal(3, items.Length);
        Assert.Contains("The JPEG 2000 image of 16 by 16 pixels has more than one colour specification", items[0].Message);
        Assert.Contains("method is not 1, 2 or 3", items[1].Message);
        Assert.Contains("different bit depths", items[2].Message);
    }

    [Fact]
    public void Iso19005_2_6_2_8_3_PinsTodayAJp2FileWithColourChannelsOfDifferentDepthsIsPassedThroughAndFailsVeraPdf()
    {
        // The ihdr bit depth is 0xFF, which says the depths are in a bpcc box, one byte per channel: 8, 8 and 4 bits.
        var kind = DifferentDepthsKind();
        var image = Written(ImageFile(PdfConformance.None, kind));
        Assert.Contains(Jp2Boxes(Jp2Boxes(image.Raw).Single(b => b.Type == "jp2h").Payload), b => b.Type == "bpcc");
        Assert.Equal(["6.2.8.3-5"], VeraFailures("2b", ImageFile(PdfConformance.PdfA2b, kind)));
    }

    /// <summary>A JP2 file of three channels whose depths are 8, 8 and 4 bits, given by a bpcc box.</summary>
    private static Kind DifferentDepthsKind() => new("jp2-depths", Jp2File(JpxCodestream(16, 16, 3, 7, 0, [8, 8, 4]), 3, 16,
        [7, 7, 3]), 16, 16, "DeviceRGB", 8, "JPXDecode");

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWhoseOnlyColourSpecificationIsCieJabIsRefused()
    {
        // Enumerated colour space 19 is CIEJab, which 7.4.9 of ISO 32000-2 excludes. With neither an ICC profile nor
        // another specification the loader refuses; neither /DeviceRGB nor an absent ColorSpace would be valid.
        var kind = new Kind("jp2-cielab", Jp2File(JpxCodestream(16, 16, 3), 3, 19), 16, 16, "DeviceRGB", 8, "JPXDecode");
        var e = Assert.Throws<InvalidDataException>(() => ImageFile(PdfConformance.None, kind));
        Assert.Contains("CIEJab", e.Message);
        Assert.Throws<InvalidDataException>(() => ImageFile(PdfConformance.PdfA2b, kind));
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(JpxCodestream(16, 16, 3), 3, 19,
            extraEnumerated: 19)));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWithCieJabAndAnIccProfileKeepsBothColourBoxesAndTheDeviceName()
    {
        // Two colour boxes and none a device space: the name stays, because without it veraPDF finds no box with an
        // APPROX of 1 and fails the file under PDF/A-2b.
        var kind = new Kind("jp2-cielab-icc", Jp2File(JpxCodestream(16, 16, 3), 3, 19, icc: true), 16, 16, "DeviceRGB", 8,
            "JPXDecode");
        var image = Written(ImageFile(PdfConformance.None, kind));
        Assert.Equal("DeviceRGB", image.Name("ColorSpace"));
        var colours = Jp2Boxes(Jp2Boxes(image.Raw).Single(b => b.Type == "jp2h").Payload).Where(b => b.Type == "colr")
            .Select(b => (int)b.Payload[0]).ToArray();
        Assert.Equal([1, 2], colours);
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJp2FileWithCieJabAndAnotherEnumeratedSpaceIsNotRefused()
    {
        // sYCC beside CIEJab is a second specification, so the file is not CIEJab only; two boxes keep the name.
        var image = Written(ImageFile(PdfConformance.None, new Kind("jp2-cielab-sycc", Jp2File(JpxCodestream(16, 16, 3), 3,
            19, extraEnumerated: 18), 16, 16, "DeviceRGB", 8, "JPXDecode")));
        Assert.Equal("DeviceRGB", image.Name("ColorSpace"));
    }

    [Fact]
    public void Iso32000_2_7_4_9_AJpxCodestreamOutsideTheBaselineFeatureSetIsRefused()
    {
        // Rsiz 0x8001: Part 2 (bit 15) with the variable DC offset capability (bit 0), which ISO/IEC 15444-2:2004,
        // Table A.2, says is required to decode. The JPX baseline (M.9.2.3) does not include it.
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(JpxCodestream(16, 16, 3, 7, 0x8001)));
        Assert.Contains("0x8001", e.Message);
    }

    // Table A.2 bits that are required to decode, other than bit 8: 0, 1, 4, 5, 6, 7, 10, 11. Each is refused alone and
    // beside the bits that pass (bit 8, the useful bits 2, 3 and 9).
    [Theory]
    [InlineData(0x8001)]
    [InlineData(0x8002)]
    [InlineData(0x8010)]
    [InlineData(0x8020)]
    [InlineData(0x8040)]
    [InlineData(0x8080)]
    [InlineData(0x8400)]
    [InlineData(0x8800)]
    [InlineData(0x8FFF)]
    [InlineData(0x8101)]
    [InlineData(0x860D)]
    public void Iso32000_2_7_4_9_ARsizRequiringAPartTwoCapabilityOutsideTheBaselineIsRefused(int rsiz)
    {
        var codestream = JpxCodestream(16, 16, 3, 7, rsiz);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(codestream));
        Assert.Contains($"0x{rsiz:X4}", e.Message);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(codestream, 3, 16)));
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(codestream));
    }

    // ISO/IEC 15444-1, Table A.10: bit 14 marks extended capabilities through a CAP marker.
    [Theory]
    [InlineData(0x4000)]
    [InlineData(0x4001)]
    [InlineData(0xC000)]
    [InlineData(0x7FFF)]
    public void Iso32000_2_7_4_9_ARsizWithTheExtendedCapabilitiesBitIsRefused(int rsiz)
    {
        var codestream = JpxCodestream(16, 16, 3, 7, rsiz);
        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(codestream));
        Assert.Contains("0x4000", e.Message);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(codestream, 3, 16)));
        Assert.Throws<InvalidDataException>(() => LayoutImage.FromBytes(codestream));
    }

    // Part 1 only, Part 2 with nothing required (0x8000), the useful bits 2, 3 and 9, and the multiple component
    // transformation bit 8, which the baseline allows in its restricted decorrelation form. A value below 0x4000 has
    // the top two bits 00, which ISO/IEC 15444-1, Table A.10, gives to the Part 1 profiles, and Table A.2 of Part 2
    // defines the capability bits only under the prefix 10, so 0x0FFF and 0x3FFF are not Part 2 capabilities. Bits
    // 12 and 13 are reserved in Table A.2 and are not examined, with or without bit 15: 0x9000, 0xA000, 0xB000.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(0x0FFF)]
    [InlineData(0x3FFF)]
    [InlineData(0x8000)]
    [InlineData(0x8004)]
    [InlineData(0x8008)]
    [InlineData(0x8200)]
    [InlineData(0x8100)]
    [InlineData(0x830C)]
    [InlineData(0x8208)]
    [InlineData(0x9000)]
    [InlineData(0xA000)]
    [InlineData(0xB000)]
    [InlineData(0x9100)]
    public void Iso32000_2_7_4_9_ARsizWithOnlyBaselineOrUsefulPartTwoBitsIsPassedThroughByteForByte(int rsiz)
    {
        var codestream = JpxCodestream(16, 16, 3, 7, rsiz);
        var image = Written(ImageFile(PdfConformance.None, new Kind("jpx-rsiz", codestream, 16, 16, "DeviceRGB", 8,
            "JPXDecode")));
        Assert.Equal(codestream, Jp2Boxes(image.Raw).Single(b => b.Type == "jp2c").Payload);
        var jp2 = Written(ImageFile(PdfConformance.None, new Kind("jp2-rsiz", Jp2File(codestream, 3, 16), 16, 16,
            "DeviceRGB", 8, "JPXDecode")));
        Assert.Equal(codestream, Jp2Boxes(jp2.Raw).Single(b => b.Type == "jp2c").Payload);
    }

    // SOC, a COM segment, then SIZ: the SIZ marker segment does not follow SOC at once.
    private static byte[] ComBeforeSiz(byte[] codestream) => [0xFF, 0x4F, 0xFF, 0x64, 0, 4, 0, 1, .. codestream[2..]];

    [Theory]
    [InlineData(0x8001)]
    [InlineData(0x4000)]
    public void Iso32000_2_7_4_9_TheRsizOfAnUnexaminedCodestreamIsReadWhereTheLoaderTakesTheDimensionsFromIt(int rsiz)
    {
        // The Rsiz check has three reaches: a bare codestream, the jp2c of a JP2 file whose codestream starts SOC then
        // SIZ, and a JP2 file whose dimensions come from the codestream because it has no jp2h box or no ihdr box,
        // where SIZ is found by scanning past the COM segment. Here SIZ follows a COM segment.
        var codestream = ComBeforeSiz(JpxCodestream(16, 16, 3, 7, rsiz));
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(codestream));
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(codestream, 3, 16, noJp2h: true)));
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(Jp2File(codestream, 3, 16, noIhdr: true)));
        // A JP2 file with a usable ihdr box and a codestream that does not start SOC then SIZ is not examined: the
        // bytes are the ones a 2.3.3 save wrote.
        var kept = Written(ImageFile(PdfConformance.None, new Kind("jp2-com", Jp2File(codestream, 3, 16), 16, 16, "DeviceRGB", 8,
            "JPXDecode")));
        Assert.Equal(codestream, Jp2Boxes(kept.Raw).Single(b => b.Type == "jp2c").Payload);
    }

    [Theory]
    [InlineData(0, 16, 0x8001)]
    [InlineData(16, 0, 0x8001)]
    [InlineData(0, 16, 0x4000)]
    [InlineData(16, 0, 0x4000)]
    public void Iso32000_2_7_4_9_AnIhdrBoxWithAZeroHeightOrWidthIsNoUsableIhdrAndItsCodestreamIsExamined(int height, int width,
        int rsiz)
    {
        // The dimensions come from the codestream when the ihdr box gives a zero height or width, so the Rsiz behind a
        // COM segment is read, as for a file with no ihdr box. ISO/IEC 15444-1, I.5.3.1, gives both fields 1 or more.
        var refused = Jp2FileWithIhdrSize(Jp2File(ComBeforeSiz(JpxCodestream(16, 16, 3, 7, rsiz)), 3, 16), height, width);
        Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(refused));
        // With a baseline Rsiz the same file loads, and its size is the codestream's, not the ihdr box's.
        var loaded = JpxImageLoader.Load(Jp2FileWithIhdrSize(Jp2File(ComBeforeSiz(JpxCodestream(16, 16, 3)), 3, 16), height,
            width));
        Assert.Equal((16, 16), (loaded.Width, loaded.Height));
        // An ihdr box of 16 by 16 is usable, and its codestream, which does not start with SOC and SIZ, is not examined.
        Assert.Equal(16, JpxImageLoader.Load(Jp2FileWithIhdrSize(Jp2File(ComBeforeSiz(JpxCodestream(16, 16, 3, 7, rsiz)), 3, 16),
            16, 16)).Width);
    }

    // ── PNG tRNS: only the low bits of a colour key count when the depth is below 16 ─────────────

    public static TheoryData<string> StrayBitKeyNames() => new() { "grey8", "grey4", "rgb8" };

    private static (Kind Kind, int[] Needed) StrayBitKey(string name) => name switch
    {
        // PNG 3rd edition, tRNS: for depths below 16 decoders mask the unused high bits to 0 before using the value.
        "grey8" => (KindTable["png-grey-key8-stray-bits"], [16, 16]),
        "grey4" => (KindTable["png-grey-key4-stray-bits"], [85, 85]),
        _ => (KindTable["png-rgb-key8-stray-bits"], [255, 255, 0, 0, 0, 0]),
    };

    [Theory]
    [MemberData(nameof(StrayBitKeyNames))]
    public void Iso32000_1_8_9_6_4_APngKeyWithBitsAboveTheDepthIsMaskedBeforeItIsWritten(string name)
    {
        var (kind, needed) = StrayBitKey(name);
        var image = Written(ImageFile(PdfConformance.PdfA2b, kind));
        var values = Assert.IsType<PdfArray>(image.Dict.Get(N("Mask"))).Items().Select(v => (int)Num(v)).ToArray();
        Assert.Equal(needed, values);
        Assert.All(values, v => Assert.InRange(v, 0, (1 << kind.Bpc!.Value) - 1));
    }

    [Fact]
    public void Iso32000_1_8_9_6_4_PinsTodayReducingToEightBitsWidensASixteenBitKeyToAllSamplesWithTheSameHighByte()
    {
        // The key 0x1234 and the samples 0x1234 and 0x1299 become the key 0x12 over the samples 0x12 and 0x12, so both
        // pixels are masked. The result is inside the range, so no clause is broken; ImageLoadOptions does not say it.
        var png = Png(2, 1, 16, 0, [0x12, 0x34, 0x12, 0x99], 4, null, [0x12, 0x34]);
        var image = LayoutImage.FromBytes(png, new ImageLoadOptions { BitDepth = ImageBitDepth.ReduceToEight });
        var doc = NewDocument(PdfConformance.PdfA2b);
        doc.Add(new LayoutImage(image.Image) { Width = 40, Height = 20 });
        var written = Written(Save(doc));
        Assert.Equal("1212", Convert.ToHexString(written.Decoded));
        Assert.Equal([0x12, 0x12], Assert.IsType<PdfArray>(written.Dict.Get(N("Mask"))).Items().Select(v => (int)Num(v)).ToArray());
    }

    // ── 7.4.7: a JBIG2 stream in a PDF has no file header, end-of-page or end-of-file segment ─────

    [Fact]
    public void Iso32000_2_7_4_7_TheJbig2FileHeaderAndTheEndOfPageAndEndOfFileSegmentsAreNotWritten()
    {
        // The source has the ID string, a page-information segment, a region, an end-of-page segment (type 49) and an
        // end-of-file segment (type 51).
        var source = new List<byte>(Jbig2(16, 16));
        source.AddRange(Jbig2Segment(2, 49, 1, []));
        source.AddRange(Jbig2Segment(3, 51, 0, []));
        Assert.Equal([0x97, 0x4A, 0x42, 0x32], source.Take(4).ToArray());
        var image = Written(ImageFile(PdfConformance.PdfA2b, new Kind("jbig2-framed", [.. source], 16, 16, "DeviceGray", 1,
            "JBIG2Decode")));

        Assert.NotEqual([0x97, 0x4A, 0x42, 0x32], image.Raw.Take(4).ToArray());
        Assert.Equal([48, 39], SegmentTypes(image.Raw));
    }

    [Fact]
    public void Iso32000_2_7_4_7_AFullAnnexDFileHeaderIsReadAndNotCopied()
    {
        // ID string, flags (sequential, page count known), a page count of 1, the segments and an end of page.
        byte[] source = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0, 0, 0, 1, .. Jbig2(16, 16)[8..],
            .. Jbig2Segment(2, 49, 1, [])];
        var image = Written(ImageFile(PdfConformance.PdfA2b, new Kind("jbig2-file", source, 16, 16, "DeviceGray", 1,
            "JBIG2Decode")));

        Assert.Equal([48, 39], SegmentTypes(image.Raw));
    }

    private static List<int> SegmentTypes(byte[] body)
    {
        var types = new List<int>();
        var at = 0;
        while (at + 11 <= body.Length)
        {
            types.Add(body[at + 4] & 0x3F);
            at += 11 + System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(body.AsSpan(at + 7));
        }

        return types;
    }

    // ── The same source through a loader and through the factory ─────────────────────────────────

    [Theory]
    [MemberData(nameof(KindNames))]
    public void Iso32000_1_8_9_5_TheFactoryWritesTheFileTheLoaderWouldHave(string name)
    {
        var kind = KindTable[name];
        PdfImageXObject viaLoader = kind.Filter switch
        {
            "DCTDecode" => JpegImageLoader.Load(kind.Bytes),
            "JBIG2Decode" => Jbig2ImageLoader.Load(kind.Bytes),
            "JPXDecode" => JpxImageLoader.Load(kind.Bytes),
            _ => name.StartsWith("png", StringComparison.Ordinal) ? PngImageLoader.Load(kind.Bytes)
                : name.StartsWith("gif", StringComparison.Ordinal) ? GifImageLoader.Load(kind.Bytes)
                : name.StartsWith("bmp", StringComparison.Ordinal) ? BmpImageLoader.Load(kind.Bytes)
                : TiffImageLoader.Load(kind.Bytes),
        };

        byte[] Build(PdfImageXObject image)
        {
            var doc = NewDocument(PdfConformance.None);
            doc.Add(new LayoutImage(image) { Width = 40, Height = 20 });
            return Save(doc);
        }

        // The construct: both files hold one image of the kind's size.
        var viaFactory = LayoutImage.FromBytes(kind.Bytes).Image;
        Assert.Equal((kind.Width, kind.Height), (viaLoader.Width, viaLoader.Height));
        Assert.Equal((kind.Width, kind.Height), (viaFactory.Width, viaFactory.Height));

        // The two files are the same bytes, so the factory adds nothing the loader would not write.
        Assert.Equal(Build(viaLoader), Build(viaFactory));
    }
}
