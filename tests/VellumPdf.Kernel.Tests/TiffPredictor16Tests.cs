// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using VellumPdf.Images;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// 16-bit samples with Predictor 2 (TIFF 6.0, section 14): the difference is between sample values,
/// and the byte-order mark says how a value is stored (section 2). The stored differences below are
/// written out by hand; they carry from the low byte into the high byte and wrap at 65,536.
/// </summary>
public sealed class TiffPredictor16Tests
{
    public static TheoryData<bool, int, int, int, int, int> Layouts()
    {
        var data = new TheoryData<bool, int, int, int, int, int>();
        foreach (var littleEndian in new[] { true, false })
            foreach (var compression in new[] { 1, 5, 32773 })
                foreach (var planar in new[] { 1, 2 })
                    foreach (var spp in new[] { 1, 3, 4 })
                        foreach (var rowsPerStrip in new[] { 1, 2 })
                            foreach (var predictor in new[] { 1, 2 })
                                data.Add(littleEndian, compression, planar, spp, rowsPerStrip, predictor);
        return data;
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Sixteen_bit_samples_decode_to_their_values(
        bool littleEndian, int compression, int planar, int spp, int rowsPerStrip, int predictor)
    {
        // Two rows. One sample: three pixels a row. Three and four samples: two pixels a row.
        ushort[] values = spp switch
        {
            1 => [0x00FF, 0x0101, 0x0100, 0xFFFF, 0x0001, 0x8080],
            3 => [0x00FF, 0xFFFF, 0x1234, 0x0101, 0x0001, 0x12F0,
                  0xFF80, 0x0000, 0x8000, 0x0080, 0xFFFF, 0x7FFF],
            _ => [0x00FF, 0xFFFF, 0x1234, 0x00F0, 0x0101, 0x0001, 0x12F0, 0x0110,
                  0xFF80, 0x0000, 0x8000, 0xFFF0, 0x0080, 0xFFFF, 0x7FFF, 0x0010],
        };
        ushort[] differences = spp switch
        {
            1 => [0x00FF, 0x0002, 0xFFFF, 0xFFFF, 0x0002, 0x807F],
            3 => [0x00FF, 0xFFFF, 0x1234, 0x0002, 0x0002, 0x00BC,
                  0xFF80, 0x0000, 0x8000, 0x0100, 0xFFFF, 0xFFFF],
            _ => [0x00FF, 0xFFFF, 0x1234, 0x00F0, 0x0002, 0x0002, 0x00BC, 0x0020,
                  0xFF80, 0x0000, 0x8000, 0xFFF0, 0x0100, 0xFFFF, 0xFFFF, 0x0020],
        };
        var width = spp == 1 ? 3 : 2;

        var tiff = Build(
            width, height: 2, spp, predictor == 2 ? differences : values,
            littleEndian, compression, planar, rowsPerStrip, predictor);
        var image = TiffImageLoader.Load(tiff);

        var colours = spp == 4 ? 3 : spp;
        var expectedColour = values.Where((_, i) => i % spp < colours).ToArray();
        Assert.Equal(BigEndian(expectedColour), Inflate(image.BuildStream()));
        if (spp == 4)
        {
            var expectedAlpha = values.Where((_, i) => i % spp == 3).ToArray();
            Assert.Equal(BigEndian(expectedAlpha), Inflate(image.SMask!));
        }
    }

    private static byte[] BigEndian(ushort[] values)
        => values.SelectMany(v => new[] { (byte)(v >> 8), (byte)v }).ToArray();

    private static byte[] Inflate(VellumPdf.Core.PdfStream stream)
    {
        using var written = new MemoryStream();
        stream.WriteTo(new VellumPdf.IO.PdfWriter(written));
        var raw = written.ToArray().AsSpan();
        var start = raw.IndexOf("\nstream\n"u8) + 8;
        var end = raw.LastIndexOf("\nendstream"u8);

        using var inflated = new MemoryStream();
        using (var z = new ZLibStream(new MemoryStream(raw[start..end].ToArray()), CompressionMode.Decompress))
            z.CopyTo(inflated);
        return inflated.ToArray();
    }

    // Header, strips, the two strip arrays, then the directory.
    private static byte[] Build(
        int width, int height, int spp, ushort[] stored,
        bool littleEndian, int compression, int planar, int rowsPerStrip, int predictor)
    {
        using var ms = new MemoryStream();

        void U16(int v)
        {
            ms.WriteByte((byte)(littleEndian ? v : v >> 8));
            ms.WriteByte((byte)(littleEndian ? v >> 8 : v));
        }

        void U32(long v)
        {
            U16((int)(littleEndian ? v & 0xFFFF : v >> 16));
            U16((int)(littleEndian ? v >> 16 : v & 0xFFFF));
        }

        ms.WriteByte((byte)(littleEndian ? 'I' : 'M'));
        ms.WriteByte((byte)(littleEndian ? 'I' : 'M'));
        U16(42);
        U32(0); // directory offset, written last

        var offsets = new List<long>();
        var counts = new List<long>();
        var planes = planar == 1 ? 1 : spp;
        var samplesPerStripPixel = planar == 1 ? spp : 1;
        for (var plane = 0; plane < planes; plane++)
        {
            for (var row = 0; row < height; row += rowsPerStrip)
            {
                using var strip = new MemoryStream();
                for (var y = row; y < Math.Min(height, row + rowsPerStrip); y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        for (var s = 0; s < samplesPerStripPixel; s++)
                        {
                            var v = stored[((y * width + x) * spp) + plane + s];
                            strip.WriteByte((byte)(littleEndian ? v : v >> 8));
                            strip.WriteByte((byte)(littleEndian ? v >> 8 : v));
                        }
                    }
                }

                var data = compression switch
                {
                    5 => TiffImageTests.TiffLzwEncode(strip.ToArray()),
                    32773 => TiffImageTests.PackBitsEncode(strip.ToArray()),
                    _ => strip.ToArray(),
                };
                offsets.Add(ms.Position);
                counts.Add(data.Length);
                ms.Write(data);
            }
        }

        long offsetsValue = offsets[0];
        long countsValue = counts[0];
        if (offsets.Count > 1)
        {
            offsetsValue = ms.Position;
            offsets.ForEach(U32);
            countsValue = ms.Position;
            counts.ForEach(U32);
        }

        var directory = ms.Position;
        var entries = new List<(int Tag, int Type, int Count, long Value)>
        {
            (256, 4, 1, width),
            (257, 4, 1, height),
            (258, 3, 1, 16),
            (259, 3, 1, compression),
            (262, 3, 1, spp == 1 ? 1 : 2),
            (273, 4, offsets.Count, offsetsValue),
            (277, 3, 1, spp),
            (278, 4, 1, rowsPerStrip),
            (279, 4, counts.Count, countsValue),
            (284, 3, 1, planar),
            (317, 3, 1, predictor),
        };
        if (spp == 4)
            entries.Add((338, 3, 1, 2)); // unassociated alpha

        U16(entries.Count);
        foreach (var (tag, type, count, value) in entries)
        {
            U16(tag);
            U16(type);
            U32(count);
            if (type == 3)
            {
                U16((int)value);
                U16(0);
            }
            else
            {
                U32(value);
            }
        }

        U32(0);
        ms.Position = 4;
        U32(directory);
        return ms.ToArray();
    }
}
