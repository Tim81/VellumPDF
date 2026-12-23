// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Text;
using System.IO.Compression;
using VellumPdf.Core;

namespace VellumPdf.IO;

/// <summary>
/// Builds and writes the cross-reference stream (ISO 32000-2 §7.5.8).
///
/// Each entry of one stream is a binary row of the same size, with three fields whose widths /W names.
///
/// Entry types:
///   0  free object:         f2 = next-free obj num,  f3 = generation (65535 for head)
///   1  uncompressed object: f2 = byte offset,        f3 = generation (0)
///   2  in object stream:    f2 = ObjStm obj number,  f3 = index in ObjStm
///
/// The entry for object 0 is always type-0 (free-list head): 0 0 65535.
///
/// Widths: field 1 is 1 byte. Field 2 is 4 bytes, or 5 when a value needs it. Field 3 is 2 bytes,
/// or 3 or 4 when a value needs it: object 0 holds 65535, and an index in an object stream is one
/// less than the number of objects in it at most, a count held in an int.
/// </summary>
internal sealed class CrossReferenceStreamBuilder
{
    // W1 is fixed; W2 and W3 are computed from the largest value of their field.
    private const int W1 = 1;

    private readonly struct XrefRow
    {
        public readonly byte Type;
        public readonly long Field2;
        public readonly int Field3;

        public XrefRow(byte type, long field2, int field3)
        {
            Type = type;
            Field2 = field2;
            Field3 = field3;
        }
    }

    // Indexed by object number; slot 0 = object 0 (pre-filled with free-list head).
    private readonly List<XrefRow> _rows = [new XrefRow(0, 0, 65535)];

    /// <summary>Sets the xref entry for the given object number (1-based).</summary>
    public void SetUncompressed(int objectNumber, long byteOffset)
    {
        EnsureSlot(objectNumber);
        _rows[objectNumber] = new XrefRow(1, byteOffset, 0);
    }

    /// <summary>Sets the xref entry for a type-2 (in object stream) object.</summary>
    public void SetInObjectStream(int objectNumber, int objStmObjectNumber, int indexInObjStm)
    {
        EnsureSlot(objectNumber);
        _rows[objectNumber] = new XrefRow(2, objStmObjectNumber, indexInObjStm);
    }

    /// <summary>Total number of entries including object 0 (= /Size value).</summary>
    public int Size => _rows.Count;

    private void EnsureSlot(int objectNumber)
    {
        while (_rows.Count <= objectNumber)
            _rows.Add(new XrefRow(0, 0, 0)); // placeholder
    }

    /// <summary>
    /// Writes the complete XRef stream indirect object to <paramref name="writer"/>,
    /// including the "N 0 obj" wrapper, the stream dictionary, "stream"/"endstream", and "endobj".
    /// Follows with "startxref\nN\n%%EOF\n".
    /// Returns the byte offset of the XRef stream object (for startxref).
    ///
    /// The XRef stream's own type-1 xref entry is included in the table (pointing to
    /// <paramref name="xrefObjNumber"/> at the offset where this method starts writing).
    /// </summary>
    public long WriteXRefStream(
        PdfWriter writer,
        int xrefObjNumber,
        PdfIndirectReference catalogRef,
        PdfIndirectReference? infoRef,
        ReadOnlySpan<byte> documentId)
    {
        var xrefOffset = writer.Position;

        // Record the XRef stream's own type-1 entry so /Size covers it.
        SetUncompressed(xrefObjNumber, xrefOffset);

        var w2 = ComputeW2(_rows);
        var w3 = ComputeW3(_rows);

        // Encode the rows into binary
        var decoded = EncodeRows(w2, w3);

        // FlateDecode compress (ZLib, RFC 1950)
        var compMs = new MemoryStream();
        using (var z = new ZLibStream(compMs, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(decoded);
        var compressed = compMs.ToArray();

        // Build the XRef stream dictionary (which IS the trailer dict)
        var dict = new PdfDictionary()
            .Set(PdfName.Type, new PdfName("XRef"))
            .Set(PdfName.Size, Size)
            .Set(new PdfName("W"), new PdfArray([
                new PdfInteger(W1),
                new PdfInteger(w2),
                new PdfInteger(w3)
            ]))
            .Set(PdfName.Root, catalogRef)
            .Set(PdfName.Filter, PdfName.FlateDecode)
            .Set(PdfName.Length, compressed.Length);

        if (infoRef is not null)
            dict.Set(PdfName.Info, infoRef);

        if (!documentId.IsEmpty && documentId.Length == 16)
        {
            var hexId = new PdfHexString(documentId.ToArray());
            var hexId2 = new PdfHexString(documentId.ToArray());
            dict.Set(PdfName.ID, new PdfArray([hexId, hexId2]));
        }

        // Write "N 0 obj\n<dict>\nstream\n<compressed>\nendstream\nendobj\n"
        WriteInt(writer, xrefObjNumber);
        writer.WriteAscii(" 0 obj\n"u8);
        dict.WriteTo(writer);
        writer.WriteAscii("\nstream\n"u8);
        writer.WriteRaw(compressed);
        writer.WriteAscii("\nendstream\nendobj\n"u8);

        // startxref + %%EOF
        writer.WriteAscii("startxref\n"u8);
        WriteInt(writer, xrefOffset);
        writer.WriteAscii("\n%%EOF\n"u8);

        return xrefOffset;
    }

    private static int ComputeW2(IReadOnlyList<XrefRow> rows)
    {
        long maxField2 = 0;
        foreach (var row in rows)
            if (row.Field2 > maxField2) maxField2 = row.Field2;
        if (maxField2 <= 0xFFFFFFFFL) return 4;
        if (maxField2 <= 0xFFFFFFFFFFL) return 5;
        throw new NotSupportedException(
            $"Maximum byte offset {maxField2} requires more than 5 bytes in the xref stream W2 field; " +
            "files larger than ~1 TB are not supported.");
    }

    // Two bytes at least, so a table whose values fit them is written as [1 w2 2]. Field3 is an int,
    // so four bytes hold every value.
    private static int ComputeW3(IReadOnlyList<XrefRow> rows)
    {
        var maxField3 = 0;
        foreach (var row in rows)
            if (row.Field3 > maxField3) maxField3 = row.Field3;
        if (maxField3 <= 0xFFFF) return 2;
        return maxField3 <= 0xFFFFFF ? 3 : 4;
    }

    private byte[] EncodeRows(int w2, int w3)
    {
        var rowSize = W1 + w2 + w3;
        var buf = new byte[_rows.Count * rowSize];
        var pos = 0;
        foreach (var row in _rows)
        {
            // Field 1: type (1 byte)
            buf[pos] = row.Type;
            pos += W1;

            // Field 2: w2 bytes big-endian
            var f2 = row.Field2;
            for (var shift = (w2 - 1) * 8; shift >= 0; shift -= 8)
                buf[pos++] = (byte)((f2 >> shift) & 0xFF);

            // Field 3: w3 bytes big-endian
            var f3 = row.Field3;
            for (var shift = (w3 - 1) * 8; shift >= 0; shift -= 8)
                buf[pos++] = (byte)((f3 >> shift) & 0xFF);
        }
        return buf;
    }

    private static void WriteInt(PdfWriter w, long n)
    {
        Span<byte> buf = stackalloc byte[20];
        Utf8Formatter.TryFormat(n, buf, out var len);
        w.WriteAscii(buf[..len]);
    }
}
