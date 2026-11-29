// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// What the graphics and images audit (G4) builds and reads back: image files of every format the
/// factories read, generated from each format's own layout with no file on disk; the image
/// XObjects of a saved file with the dictionary entries of each; and the colour and placement
/// operators of its content streams. Fixtures use only the fonts in the tree.
/// </summary>
internal static class ConformanceAuditG4Support
{
    // ── PNG ─────────────────────────────────────────────────────────────────────────────────

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }

        return table;
    }

    private static uint Crc(byte[] type, byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type)
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data)
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var t = Encoding.ASCII.GetBytes(type);
        Span<byte> be = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(be, (uint)data.Length);
        s.Write(be);
        s.Write(t);
        s.Write(data);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(be, Crc(t, data));
        s.Write(be);
    }

    internal static byte[] Zlib(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(raw);
        return ms.ToArray();
    }

    /// <summary>
    /// A PNG of <paramref name="rows"/>, the unfiltered scanlines (each <paramref name="rowBytes"/> long),
    /// with the optional PLTE and tRNS chunks.
    /// </summary>
    internal static byte[] Png(int width, int height, int bitDepth, int colorType, byte[] rows, int rowBytes,
        byte[]? plte = null, byte[]? trns = null)
    {
        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = (byte)bitDepth;
        ihdr[9] = (byte)colorType;
        Chunk(ms, "IHDR", ihdr);
        if (plte is not null)
            Chunk(ms, "PLTE", plte);
        if (trns is not null)
            Chunk(ms, "tRNS", trns);
        var filtered = new byte[height * (rowBytes + 1)];
        for (var y = 0; y < height; y++)
            Array.Copy(rows, y * rowBytes, filtered, y * (rowBytes + 1) + 1, rowBytes);
        Chunk(ms, "IDAT", Zlib(filtered));
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    // ── JPEG, JBIG2 and JPEG 2000: headers the loaders read; the bytes pass through ──────────

    /// <summary>A baseline JPEG that holds a frame header only: start of image, SOF0, end of image.</summary>
    internal static byte[] Jpeg(int width, int height, int components)
    {
        var sof = new List<byte> { 0xFF, 0xC0, 0, (byte)(8 + 3 * components), 8, (byte)(height >> 8), (byte)height,
            (byte)(width >> 8), (byte)width, (byte)components };
        for (var c = 1; c <= components; c++)
            sof.AddRange([(byte)c, 0x11, 0]);
        return [0xFF, 0xD8, .. sof, 0xFF, 0xD9];
    }

    private static void I32(byte[] b, int at, int v) =>
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(at), v);

    private static byte[] Segment(int number, int type, int page, byte[] data)
    {
        var header = new byte[11];
        I32(header, 0, number);
        header[4] = (byte)type;
        header[5] = 0;
        header[6] = (byte)page;
        I32(header, 7, data.Length);
        return [.. header, .. data];
    }

    /// <summary>A JBIG2 file the loader reads: the ID string, a page-information segment and one MMR region.</summary>
    internal static byte[] Jbig2(int width, int height, int page = 1)
    {
        var pageInfo = new byte[19];
        I32(pageInfo, 0, width);
        I32(pageInfo, 4, height);
        var region = new byte[20];
        I32(region, 0, width);
        I32(region, 4, height);
        region[17] = 0x01;
        region[18] = 0xFF;
        region[19] = 0xFF;
        return [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A, .. Segment(0, 48, page, pageInfo),
            .. Segment(1, 39, page, region)];
    }

    /// <summary>A bare JPEG 2000 codestream: SOC, a SIZ segment and EOC.</summary>
    internal static byte[] JpxCodestream(int width, int height, int components, int ssiz = 7, int rsiz = 0,
        int[]? depths = null)
    {
        var buf = new List<byte> { 0xFF, 0x4F, 0xFF, 0x51 };
        void Be16(int v) => buf.AddRange([(byte)(v >> 8), (byte)v]);
        void Be32(int v) => buf.AddRange([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);
        Be16(38 + 3 * components);
        Be16(rsiz);
        foreach (var v in new[] { width, height, 0, 0, width, height, 0, 0 })
            Be32(v);
        Be16(components);
        for (var c = 0; c < components; c++)
            buf.AddRange([(byte)(depths is null ? ssiz : depths[c] - 1), 1, 1]);
        buf.AddRange([0xFF, 0xD9]);
        return [.. buf];
    }

    // ── BMP ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A BITMAPINFOHEADER BMP. <paramref name="pixels"/> are the rows as stored (padded to four
    /// bytes); a negative <paramref name="height"/> stores them top-down.
    /// </summary>
    internal static byte[] Bmp(int width, int height, int bitCount, byte[] pixels, byte[]? paletteBgr0 = null)
    {
        var paletteBytes = paletteBgr0?.Length ?? 0;
        var offset = 14 + 40 + paletteBytes;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)'B');
        w.Write((byte)'M');
        w.Write(offset + pixels.Length);
        w.Write(0);
        w.Write(offset);
        w.Write(40);
        w.Write(width);
        w.Write(height);
        w.Write((short)1);
        w.Write((short)bitCount);
        w.Write(0);
        w.Write(pixels.Length);
        w.Write(2835);
        w.Write(2835);
        w.Write(paletteBytes / 4);
        w.Write(0);
        if (paletteBgr0 is not null)
            w.Write(paletteBgr0);
        w.Write(pixels);
        return ms.ToArray();
    }

    // ── GIF ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A GIF89a of one frame, 2 by 1, colour indices 0 and 1, from a two-entry global table. With
    /// <paramref name="transparentIndex"/> set, a Graphic Control Extension names that index
    /// transparent.
    /// </summary>
    internal static byte[] Gif(int? transparentIndex, byte[] table6, int screenWidth = 2, int screenHeight = 1,
        int left = 0, int top = 0)
    {
        using var ms = new MemoryStream();
        ms.Write("GIF89a"u8);
        ms.Write([(byte)screenWidth, 0, (byte)screenHeight, 0, 0x80, 0, 0]);
        ms.Write(table6);
        if (transparentIndex is { } t)
            ms.Write([0x21, 0xF9, 0x04, 0x01, 0, 0, (byte)t, 0]);
        ms.Write([0x2C, (byte)left, 0, (byte)top, 0, 2, 0, 1, 0, 0]);
        // LZW, minimum code size 2: clear (4), index 0, index 1, end of information (5), 3 bits each,
        // least significant bit first: 100 000 001 101 -> 0x04 (bits 001 + 000 at 3..5... packed below).
        var bits = new List<bool>();
        foreach (var code in new[] { 4, 0, 1, 5 })
            for (var i = 0; i < 3; i++)
                bits.Add(((code >> i) & 1) != 0);
        var data = new List<byte>();
        for (var i = 0; i < bits.Count; i += 8)
        {
            var b = 0;
            for (var k = 0; k < 8 && i + k < bits.Count; k++)
                if (bits[i + k])
                    b |= 1 << k;
            data.Add((byte)b);
        }

        ms.WriteByte(2);
        ms.WriteByte((byte)data.Count);
        ms.Write([.. data]);
        ms.WriteByte(0);
        ms.WriteByte(0x3B);
        return ms.ToArray();
    }

    // ── TIFF ────────────────────────────────────────────────────────────────────────────────

    internal sealed record Tag(ushort Id, ushort Type, uint[] Values);

    /// <summary>
    /// A TIFF with one strip of <paramref name="strip"/> (StripOffsets and StripByteCounts are
    /// filled in) and, when <paramref name="secondImage"/> is set, a second directory after the first.
    /// </summary>
    internal static byte[] Tiff(bool littleEndian, IEnumerable<Tag> tags, byte[] strip, bool secondImage = false)
    {
        var list = tags.ToList();
        list.Add(new Tag(273, 4, [0]));
        list.Add(new Tag(279, 4, [(uint)strip.Length]));
        list = [.. list.OrderBy(t => t.Id)];
        var ifdSize = 2 + list.Count * 12 + 4;
        var extra = new MemoryStream();
        var entries = new MemoryStream();
        var extraStart = 8 + ifdSize;
        var stripOffsetFieldAt = -1;

        void U16(Stream s, int v)
        {
            var b = littleEndian ? new[] { (byte)v, (byte)(v >> 8) } : new[] { (byte)(v >> 8), (byte)v };
            s.Write(b);
        }

        void U32(Stream s, uint v)
        {
            var b = littleEndian
                ? new[] { (byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24) }
                : new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v };
            s.Write(b);
        }

        foreach (var t in list)
        {
            U16(entries, t.Id);
            U16(entries, t.Type);
            U32(entries, (uint)t.Values.Length);
            var size = t.Type == 3 ? 2 : 4;
            if (t.Values.Length * size <= 4)
            {
                var before = entries.Length;
                foreach (var v in t.Values)
                {
                    if (t.Type == 3)
                        U16(entries, (int)v);
                    else
                        U32(entries, v);
                }

                while (entries.Length - before < 4)
                    entries.WriteByte(0);
                if (t.Id == 273)
                    stripOffsetFieldAt = (int)before;
            }
            else
            {
                U32(entries, (uint)(extraStart + extra.Length));
                foreach (var v in t.Values)
                {
                    if (t.Type == 3)
                        U16(extra, (int)v);
                    else
                        U32(extra, v);
                }
            }
        }

        var dataOffset = (uint)(8 + ifdSize + extra.Length);
        var entryBytes = entries.ToArray();
        var patch = new MemoryStream();
        U32(patch, dataOffset);
        Array.Copy(patch.ToArray(), 0, entryBytes, stripOffsetFieldAt, 4);

        using var ms = new MemoryStream();
        ms.Write(littleEndian ? "II"u8 : "MM"u8);
        U16(ms, 42);
        U32(ms, 8);
        U16(ms, list.Count);
        ms.Write(entryBytes);
        var nextAt = 8 + ifdSize + (int)extra.Length + strip.Length;
        U32(ms, secondImage ? (uint)nextAt : 0);
        ms.Write(extra.ToArray());
        ms.Write(strip);
        if (secondImage)
        {
            // A second page: width, height, and nothing the loader would use.
            U16(ms, 2);
            foreach (var (id, v) in new[] { (256, 9u), (257, 9u) })
            {
                U16(ms, id);
                U16(ms, 3);
                U32(ms, 1);
                U16(ms, (int)v);
                U16(ms, 0);
            }

            U32(ms, 0);
        }

        return ms.ToArray();
    }

    internal static Tag Short(ushort id, params uint[] values) => new(id, 3, values);

    internal static Tag Long(ushort id, params uint[] values) => new(id, 4, values);

    /// <summary>The tags every uncompressed TIFF of this audit carries.</summary>
    internal static List<Tag> BaseTags(int width, int height, int bitsPerSample, int photometric,
        int samplesPerPixel, int compression = 1)
    {
        var bits = Enumerable.Repeat((uint)bitsPerSample, samplesPerPixel).ToArray();
        return
        [
            Short(256, (uint)width),
            Short(257, (uint)height),
            Short(258, bits),
            Short(259, (uint)compression),
            Short(262, (uint)photometric),
            Short(277, (uint)samplesPerPixel),
            Short(278, (uint)height),
        ];
    }

    // ── Image XObjects of a saved file ──────────────────────────────────────────────────────

    /// <summary>One image XObject: its dictionary, its object number, its raw body and its decoded body.</summary>
    internal sealed record ImageObject(
        string Resource, int ObjectNumber, PdfDictionary Dict, byte[] Raw, byte[] Decoded, ImageObject? SoftMask,
        int BodyOffset)
    {
        internal double Num(string key) => ConformanceAuditG2Support.Num(Dict.Get(new PdfName(key)));

        internal string? Name(string key) => Dict.Get(new PdfName(key)) is PdfName n ? n.Value : null;
    }

    /// <summary>The image XObjects each page of the file draws, each once, in resource order.</summary>
    internal static List<ImageObject> ImageObjects(Pdf pdf)
    {
        var result = new List<ImageObject>();
        var seen = new HashSet<int>();
        for (var i = 0; i < pdf.Reader.PageCount; i++)
        {
            var resources = pdf.Dict(pdf.Reader.GetPage(i).Dictionary.Get(N("Resources")));
            if (resources.Get(N("XObject")) is not { } xo)
                continue;
            foreach (var (key, value) in pdf.Dict(xo).Entries)
            {
                var reference = Assert.IsType<PdfIndirectReference>(value);
                if (!seen.Add(reference.ObjectNumber))
                    continue;
                var image = ReadImage(pdf, reference, key.Value);
                if (image.Name("Subtype") == "Image")
                    result.Add(image);
            }
        }

        return result;
    }

    private static ImageObject ReadImage(Pdf pdf, PdfIndirectReference reference, string resource)
    {
        var stream = pdf.Reader.ResolveStream(reference)!;
        ImageObject? soft = null;
        if (stream.Dictionary.Get(N("SMask")) is PdfIndirectReference mask)
            soft = ReadImage(pdf, mask, resource + "/SMask");
        return new ImageObject(resource, reference.ObjectNumber, stream.Dictionary, stream.RawBody.ToArray(),
            ImageBytes(pdf, stream), soft, stream.BodyOffset);
    }

    private static byte[] ImageBytes(Pdf pdf, VellumPdf.Reader.ParsedStream stream)
    {
        // A DCT, JPX, JBIG2 or CCITT body is not decoded by the reader; its filter name is the answer.
        var filter = stream.Dictionary.Get(N("Filter"));
        return filter is PdfName { Value: "FlateDecode" } ? pdf.Reader.GetDecodedStreamData(stream)! : stream.RawBody.ToArray();
    }

    /// <summary>The names of the keys an image dictionary holds.</summary>
    internal static string[] Keys(PdfDictionary dict) => [.. dict.Entries.Select(e => e.Key.Value).Order()];

    // ── Content streams ─────────────────────────────────────────────────────────────────────

    internal static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>The operands of every <c>cm</c> that is followed by a <c>Do</c>, in order.</summary>
    internal static List<(double[] Matrix, string Resource)> PlacedImages(string content)
    {
        var result = new List<(double[], string)>();
        double[]? last = null;
        foreach (var op in ConformanceAuditG2Support.Operators(content))
        {
            if (op.Name == "cm")
                last = [.. op.Operands.Select(D)];
            else if (op.Name == "Do" && last is not null)
                result.Add((last, op.Operands[0][1..]));
        }

        return result;
    }

    // ── Oracles ─────────────────────────────────────────────────────────────────────────────

    /// <summary>The rules veraPDF fails for <paramref name="pdf"/> under <paramref name="flavour"/>, gated.</summary>
    internal static List<string> VeraFailures(string flavour, byte[] pdf)
    {
        using var dir = new TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, pdf);
        if (!ExternalTool.TryRun("verapdf", ["--flavour", flavour, path], out var exit, out var report,
                out var stderr, out var timedOut, timeoutMs: 120_000))
            OracleGate.Unavailable("verapdf");
        Assert.False(timedOut, $"veraPDF timed out.\n{stderr}");
        Assert.True(exit is 0 or 1, $"veraPDF exited {exit}: {VeraPdfExitCode.Describe(exit)}\n{report}\n{stderr}");
        Assert.Contains("isCompliant=", report, StringComparison.Ordinal);
        return [.. Regex.Matches(report,
                "<rule specification=\"[^\"]+\" clause=\"([^\"]+)\" testNumber=\"(\\d+)\" status=\"failed\"")
            .Select(m => $"{m.Groups[1].Value}-{m.Groups[2].Value}")];
    }

    // ── Documents ───────────────────────────────────────────────────────────────────────────

    internal static bool PdfA(PdfConformance claim) =>
        claim is PdfConformance.PdfA2b or PdfConformance.PdfA2u or PdfConformance.PdfA2a;

    /// <summary>A Layout document that follows <paramref name="claim"/> and has A4 pages with 72 pt margins.</summary>
    internal static LayoutDocument NewDocument(PdfConformance claim, PdfRectangle? page = null,
        EdgeInsets? margins = null)
    {
        var doc = ConformanceAuditG2Support.LayoutDocument(claim);
        if (page is { } p)
            doc.PageSize = p;
        if (margins is { } m)
            doc.Margins = m;
        return doc;
    }

    /// <summary>The names of the operators the content holds, in order.</summary>
    internal static List<string> OperatorNames(string content) =>
        [.. ConformanceAuditG2Support.Operators(content).Select(o => o.Name)];
}
