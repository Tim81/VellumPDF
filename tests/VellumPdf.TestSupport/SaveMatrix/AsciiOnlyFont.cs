// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.TestSupport;

/// <summary>A TrueType font with its cmap replaced by one that maps U+0020 to U+007E to the glyphs
/// they had and nothing else. The new table is appended and the directory entry points at it. It is
/// in this folder because it needs Kernel, which TestSupport must not reference.</summary>
public static class AsciiOnlyFont
{
    public static byte[] Cut(byte[] font)
    {
        ushort[] glyphs;
        using (var probe = new PdfDocument())
        {
            var handle = probe.UseTrueTypeFont(font);
            glyphs = [.. Enumerable.Range(0x20, 0x5F).Select(c => handle.GetGlyphId(c))];
        }

        var table = new List<byte>();
        void Put(params int[] values)
        {
            foreach (var v in values)
            {
                table.Add((byte)(v >> 8));
                table.Add((byte)v);
            }
        }

        Put(0, 1, 3, 1, 0, 12);
        Put(4, 32 + (2 * glyphs.Length), 0, 4, 4, 1, 0, 0x7E, 0xFFFF, 0, 0x20, 0xFFFF, 0, 1, 4, 0);
        foreach (var glyph in glyphs) Put(glyph);

        var padded = font.Length + 3 & ~3;
        var result = new byte[padded + table.Count];
        font.CopyTo(result, 0);
        table.CopyTo(result, padded);
        var tables = result[4] << 8 | result[5];
        for (var i = 0; i < tables; i++)
        {
            var entry = 12 + (16 * i);
            if (result[entry] != 'c' || result[entry + 1] != 'm' || result[entry + 2] != 'a' || result[entry + 3] != 'p') continue;
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 8), (uint)padded);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(entry + 12), (uint)table.Count);
            return result;
        }

        throw new InvalidOperationException("The font has no cmap table.");
    }
}
