// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Images;
using VellumPdf.IO;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// What <see cref="ImageLoadOptions"/> does in each loader that takes it, by
/// <see cref="ImageDecodeMode"/> and <see cref="ImageBitDepth"/>: the filter and
/// <c>/BitsPerComponent</c> written, or the exception. The loaders' XML docs state these rows (#732).
/// </summary>
public sealed class ImageLoadOptionsMatrixTests
{
    private const ImageDecodeMode Pass = ImageDecodeMode.Passthrough;
    private const ImageDecodeMode Raster = ImageDecodeMode.DecodeToRaster;
    private const ImageBitDepth Keep = ImageBitDepth.Preserve;
    private const ImageBitDepth Eight = ImageBitDepth.ReduceToEight;

    private const string Refused = "NotSupportedException";

    // Input, then the result for (Passthrough, Preserve), (Passthrough, ReduceToEight),
    // (DecodeToRaster, Preserve) and (DecodeToRaster, ReduceToEight).
    private static readonly (string Input, string PassKeep, string PassEight, string RasterKeep, string RasterEight)[] Table =
    [
        ("ccitt k=0", "CCITTFaxDecode 1", "CCITTFaxDecode 1", "FlateDecode 1", "FlateDecode 1"),
        ("ccitt k=-1", "CCITTFaxDecode 1", "CCITTFaxDecode 1", Refused, Refused),
        ("ccitt k=4, 2-d row", "CCITTFaxDecode 1", "CCITTFaxDecode 1", Refused, Refused),
        ("jbig2 mmr", "JBIG2Decode 1", "JBIG2Decode 1", "FlateDecode 1", "FlateDecode 1"),
        ("jbig2 arithmetic", "JBIG2Decode 1", "JBIG2Decode 1", Refused, Refused),
        ("jpx codestream 8", "JPXDecode 8", "JPXDecode 8", Refused, Refused),
        ("jpx codestream 16", "JPXDecode 16", "JPXDecode 16", Refused, Refused),
        ("jpx jp2 16", "JPXDecode 16", "JPXDecode 16", Refused, Refused),
        ("jpx jp2 ihdr 255, 16-bit codestream", "JPXDecode 8", "JPXDecode 8", Refused, Refused),
        ("png gray 1", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("png gray 2", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("png gray 4", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("png gray 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("png gray 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("png rgb 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("png palette 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("png gray alpha 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("png rgba 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("tiff palette 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("tiff rgba 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("tiff gray 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8", "FlateDecode 8"),
        ("tiff gray 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("tiff rgb 16", "FlateDecode 16", "FlateDecode 8", "FlateDecode 16", "FlateDecode 8"),
        ("tiff group 3", "CCITTFaxDecode 1", "CCITTFaxDecode 1", "FlateDecode 1", "FlateDecode 1"),
        ("tiff group 3, 2-d row", "CCITTFaxDecode 1", "CCITTFaxDecode 1", Refused, Refused),
        ("tiff group 4", "CCITTFaxDecode 1", "CCITTFaxDecode 1", "CCITTFaxDecode 1", "CCITTFaxDecode 1"),
        ("tiff jpeg", "DCTDecode 8", "DCTDecode 8", "DCTDecode 8", "DCTDecode 8"),
    ];

    public static TheoryData<string, ImageDecodeMode, ImageBitDepth, string> Cells()
    {
        var data = new TheoryData<string, ImageDecodeMode, ImageBitDepth, string>();
        foreach (var row in Table)
        {
            data.Add(row.Input, Pass, Keep, row.PassKeep);
            data.Add(row.Input, Pass, Eight, row.PassEight);
            data.Add(row.Input, Raster, Keep, row.RasterKeep);
            data.Add(row.Input, Raster, Eight, row.RasterEight);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void EachPairOfOptions_writesThisFilterAndDepth_orThrows(
        string input, ImageDecodeMode mode, ImageBitDepth depth, string expected)
        => Assert.Equal(expected, Outcome(input, new ImageLoadOptions { DecodeMode = mode, BitDepth = depth }));

    /// <summary>A value the enumeration does not name is read as the default, not refused.</summary>
    [Theory]
    [MemberData(nameof(Inputs))]
    public void AnUndefinedValue_loadsAsTheDefaultDoes(string input)
    {
        var expected = Outcome(input, ImageLoadOptions.Default);

        Assert.Equal(expected, Outcome(input, new ImageLoadOptions { DecodeMode = (ImageDecodeMode)99 }));
        Assert.Equal(expected, Outcome(input, new ImageLoadOptions { BitDepth = (ImageBitDepth)99 }));
    }

    public static TheoryData<string> Inputs() => new(Table.Select(r => r.Input));

    /// <summary>A null <c>options</c>: the exception where the loader reads it, and otherwise what the default writes.</summary>
    [Theory]
    [MemberData(nameof(Inputs))]
    public void ANullOptions_throwsOnlyWhereItIsRead(string input)
    {
        var thrown = input switch
        {
            "jbig2 mmr" or "jbig2 arithmetic" or "jpx codestream 8" or "jpx codestream 16" or "jpx jp2 16"
                or "jpx jp2 ihdr 255, 16-bit codestream" => typeof(ArgumentNullException),
            "png gray 16" or "png rgb 16" or "png gray alpha 16" or "png rgba 16"
                or "tiff gray 16" or "tiff rgb 16" or "tiff rgba 16" or "tiff group 3"
                or "tiff group 3, 2-d row" => typeof(ArgumentNullException),
            _ => null,
        };

        if (thrown is null)
        {
            Assert.Equal(Written(Load(input, ImageLoadOptions.Default)), Written(Load(input, null!)));
            return;
        }

        var refusal = Assert.Throws(thrown, () => Load(input, null!));

        // The PNG and TIFF loaders name the parameter the caller passed.
        if (input.StartsWith("png", StringComparison.Ordinal) || input.StartsWith("tiff", StringComparison.Ordinal))
            Assert.Equal("options", ((ArgumentNullException)refusal).ParamName);
    }

    private static string Written(PdfImageXObject image)
    {
        using var ms = new MemoryStream();
        image.BuildStream().WriteTo(new PdfWriter(ms));
        return Encoding.Latin1.GetString(ms.ToArray());
    }

    private static string Outcome(string input, ImageLoadOptions options)
    {
        try
        {
            var text = Written(Load(input, options));
            var filter = Regex.Match(text, @"/Filter\s+\[?\s*/(\w+)").Groups[1].Value;
            var bits = Regex.Match(text, @"/BitsPerComponent\s+(\d+)").Groups[1].Value;
            return filter + " " + bits;
        }
        catch (NotSupportedException)
        {
            return Refused;
        }
    }

    private static PdfImageXObject Load(string input, ImageLoadOptions options) => input switch
    {
        "ccitt k=0" => CcittImageLoader.Load(
            CcittImageTests.BuildAllWhite1D_8wide_2rows(), 8, 2, new CcittOptions { K = 0, EncodedByteAlign = true }, options),
        "ccitt k=-1" => CcittImageLoader.Load(
            CcittImageTests.BuildAllWhiteG4(8, 8), 8, 8, new CcittOptions { K = -1 }, options),
        "jbig2 mmr" => Jbig2ImageLoader.Load(Jbig2ImageTests.BuildJbig2WithMmrRegion(8, 8, [0xFF]), options),
        "jbig2 arithmetic" => Jbig2ImageLoader.Load(
            Jbig2ImageTests.BuildJbig2WithMmrRegion(8, 8, [0xFF, 0xFF], grFlags: 0x00), options),
        // An end-of-line code, then the tag bit 0 of a two-dimensional row.
        "ccitt k=4, 2-d row" => CcittImageLoader.Load(
            [0x00, 0x10], 8, 2, new CcittOptions { K = 4, EndOfLine = true }, options),
        "jpx codestream 8" => JpxImageLoader.Load(JpxImageTests.BuildRawCodestream(8, 8, 1, 8), options),
        "jpx codestream 16" => JpxImageLoader.Load(JpxImageTests.BuildRawCodestream(8, 8, 1, 16), options),
        "jpx jp2 16" => JpxImageLoader.Load(JpxImageTests.BuildJp2File(8, 8, 1, 16, colrEnum: 17).File, options),
        "jpx jp2 ihdr 255, 16-bit codestream" => JpxImageLoader.Load(Jp2WithIhdrDepth255(), options),
        "png gray 1" => PngImageLoader.Load(Png(colorType: 0, bitDepth: 1, rowBytes: 1), options),
        "png gray 2" => PngImageLoader.Load(Png(colorType: 0, bitDepth: 2, rowBytes: 1), options),
        "png gray 4" => PngImageLoader.Load(Png(colorType: 0, bitDepth: 4, rowBytes: 1), options),
        "png gray 8" => PngImageLoader.Load(Png(colorType: 0, bitDepth: 8, rowBytes: 2), options),
        "png gray 16" => PngImageLoader.Load(Png(colorType: 0, bitDepth: 16, rowBytes: 4), options),
        "png rgb 16" => PngImageLoader.Load(Png(colorType: 2, bitDepth: 16, rowBytes: 12), options),
        "png palette 8" => PngImageLoader.Load(Png(colorType: 3, bitDepth: 8, rowBytes: 2, palette: [1, 2, 3]), options),
        "png gray alpha 16" => PngImageLoader.Load(Png(colorType: 4, bitDepth: 16, rowBytes: 8), options),
        "png rgba 16" => PngImageLoader.Load(Png(colorType: 6, bitDepth: 16, rowBytes: 16), options),
        // ColorMap: three SHORT values, at the offset just past the directory.
        "tiff palette 8" => TiffImageLoader.Load(Tiff(1, 8, 3, 1, [0, 0], colorMap: true), options),
        "tiff rgba 16" => TiffImageLoader.Load(Tiff(1, 16, 2, 4, new byte[16]), options),
        "tiff gray 8" => TiffImageLoader.Load(Tiff(1, 8, 1, 1, [1, 2]), options),
        "tiff gray 16" => TiffImageLoader.Load(Tiff(1, 16, 1, 1, [1, 2, 3, 4]), options),
        "tiff rgb 16" => TiffImageLoader.Load(Tiff(1, 16, 2, 3, new byte[12]), options),
        // Compression 2 is byte-aligned one-dimensional Group 3; two white rows 8 wide.
        "tiff group 3" => TiffImageLoader.Load(
            Tiff(2, 1, 0, 1, CcittImageTests.BuildAllWhite1D_8wide_2rows(), width: 8, height: 2), options),
        // Compression 3 with T4Options bit 0, and the same two bytes as the CCITT row.
        "tiff group 3, 2-d row" => TiffImageLoader.Load(
            Tiff(3, 1, 0, 1, [0x00, 0x10], width: 8, height: 2, t4Options: 1), options),
        "tiff group 4" => TiffImageLoader.Load(
            TiffImageTests.BuildTiffG4(8, 8, 0, CcittImageTests.BuildAllWhiteG4(8, 8)), options),
        "tiff jpeg" => TiffImageLoader.Load(
            TiffImageTests.BuildTiffWithJpeg7(TiffImageTests.BuildMinimalJpeg(8, 8)), options),
        _ => throw new ArgumentOutOfRangeException(nameof(input), input, null),
    };

    private static byte[] Jp2WithIhdrDepth255()
    {
        var file = JpxImageTests.BuildJp2File(8, 8, 1, 16, colrEnum: 17).File;
        // ihdr: type, height (4), width (4), component count (2), then the depth byte.
        var ihdr = file.AsSpan().IndexOf("ihdr"u8);
        file[ihdr + 14] = 0xFF;
        return file;
    }

    /// <summary>A two-pixel-wide, one-row PNG of zero samples. The loader reads no CRC.</summary>
    private static byte[] Png(byte colorType, byte bitDepth, int rowBytes, byte[]? palette = null)
    {
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, 2);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), 1);
        ihdr[8] = bitDepth;
        ihdr[9] = colorType;

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(new byte[1 + rowBytes]); // filter type 0, then the row

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string type, byte[] data)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)data.Length);
            png.Write(length);
            png.Write(Encoding.ASCII.GetBytes(type));
            png.Write(data);
            png.Write(new byte[4]);
        }

        Chunk("IHDR", ihdr);
        if (palette is not null)
            Chunk("PLTE", palette);
        Chunk("IDAT", compressed.ToArray());
        Chunk("IEND", []);
        return png.ToArray();
    }

    /// <summary>A little-endian, single-strip TIFF with the directory after the strip.</summary>
    private static byte[] Tiff(
        ushort compression, ushort bitsPerSample, ushort photometric, ushort samples, byte[] strip,
        int width = 2, int height = 1, bool colorMap = false, uint? t4Options = null)
    {
        var entries = new List<(ushort Tag, ushort Type, uint Count, uint Value)>
        {
            (256, 4, 1, (uint)width), (257, 4, 1, (uint)height), (258, 4, 1, bitsPerSample),
            (259, 4, 1, compression), (262, 4, 1, photometric), (273, 4, 1, 8), (277, 4, 1, samples),
            (278, 4, 1, (uint)height), (279, 4, 1, (uint)strip.Length),
        };
        if (t4Options is { } t4)
            entries.Add((292, 4, 1, t4));
        // Header (8), strip, entry count (2), 12 bytes per entry, next-directory offset (4).
        var mapOffset = 8 + strip.Length + 2 + (12 * (entries.Count + 1)) + 4;
        if (colorMap)
            entries.Add((320, 3, 3, (uint)mapOffset));
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write((uint)(8 + strip.Length));
        writer.Write(strip);
        writer.Write((ushort)entries.Count);
        foreach (var (tag, type, count, value) in entries)
        {
            writer.Write(tag);
            writer.Write(type); // 3 is SHORT, 4 is LONG
            writer.Write(count);
            writer.Write(value);
        }

        writer.Write(0u);
        if (colorMap)
            writer.Write(new byte[6]);
        return ms.ToArray();
    }
}
