// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.IO;
using VellumPdf.Reader;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Field 3 of a type 2 cross-reference stream entry is the index of the object within its object
/// stream (ISO 32000-2, 7.5.8.3, Table 18). The entries are read from the bytes and compared with
/// the object stream's own header, because <c>VellumPdf.Reader</c> finds a member by its object
/// number and so does not notice a wrong index.
/// </summary>
public sealed partial class CrossReferenceStreamIndexWidthTests
{
    private const int Elements = 66_000;

    private static readonly Lazy<byte[]> Tagged = new(SaveTagged);

    [Theory]
    [InlineData(65_536, 2)]
    [InlineData(65_537, 3)]
    public void Registry_everyType2EntryHoldsTheIndexFromTheHeader(int packed, int width)
    {
        var file = Parse(WriteRegistry(packed));

        Assert.Equal([1, 4, width], file.W);
        AssertEntriesMatchHeader(file, packed);
    }

    [Fact]
    public void Save_66000Elements_everyType2EntryHoldsTheIndexFromTheHeader()
    {
        var file = Parse(Tagged.Value);

        Assert.Equal([1, 4, 3], file.W);
        AssertEntriesMatchHeader(file, file.Header.Count);
        Assert.True(file.Header.Count > 65_536);
    }

    [Fact]
    public void Registry_65537Objects_readerResolvesTheLastOne()
    {
        using var reader = PdfReader.Open(WriteRegistry(65_537));

        var last = reader.Resolve(65_537);

        Assert.Equal(65_537, Assert.IsType<PdfInteger>(last).Value);
    }

    [Fact]
    public void Save_66000Elements_popplerReadsEveryElement()
    {
        using var dir = new TempDir();
        var path = dir.Path("subject.pdf");
        File.WriteAllBytes(path, Tagged.Value);
        if (!ExternalTool.TryRun("pdfinfo", ["-struct", path], out var exit, out var text, out var stderr, out var timedOut))
            OracleGate.Unavailable("pdfinfo");

        Assert.True(exit == 0 && !timedOut, $"pdfinfo -struct exit {exit}, stderr: {stderr}");
        Assert.Equal(Elements, ParagraphLine().Count(text));
    }

    /// <summary>A file whose indexes fit two bytes keeps the two-byte third field, row for row.</summary>
    [Fact]
    public void SmallFile_rowsArePinned()
    {
        var bytes = WriteRegistry(3);
        var file = Parse(bytes);
        var offsets = new[] { "4 0 obj", "5 0 obj" }
            .Select(m => Encoding.Latin1.GetString(bytes).IndexOf(m, StringComparison.Ordinal))
            .ToArray();

        Assert.Equal([1, 4, 2], file.W);
        Assert.Equal(
            "00" + "00000000" + "FFFF"
            + "02" + "00000004" + "0000"
            + "02" + "00000004" + "0001"
            + "02" + "00000004" + "0002"
            + "01" + offsets[0].ToString("X8", CultureInfo.InvariantCulture) + "0000"
            + "01" + offsets[1].ToString("X8", CultureInfo.InvariantCulture) + "0000",
            Convert.ToHexString(file.Rows));
    }

    [Theory]
    [InlineData(0xFFFF, 2, "FFFF")]
    [InlineData(0x1_0000, 3, "010000")]
    [InlineData(0xFF_FFFF, 3, "FFFFFF")]
    [InlineData(0x100_0000, 4, "01000000")]
    [InlineData(int.MaxValue, 4, "7FFFFFFF")]
    public void Builder_thirdFieldIsAsWideAsTheLargestIndex(int index, int width, string field3)
    {
        var builder = new CrossReferenceStreamBuilder();
        builder.SetInObjectStream(1, 2, index);
        var ms = new MemoryStream();
        var writer = new PdfWriter(ms);
        builder.WriteXRefStream(writer, 2, new PdfIndirectReference(1), infoRef: null, documentId: default);
        writer.Flush();

        var (w, rows) = XrefStream(ms.ToArray(), 0);

        Assert.Equal([1, 4, width], w);
        Assert.Equal("0200000002" + field3, Convert.ToHexString(rows, 5 + width, 5 + width));
    }

    // ── Writers ──────────────────────────────────────────────────────────────

    /// <summary>Object 1 is the catalog; object n is the integer n. None is a stream, so all are packed.</summary>
    private static byte[] WriteRegistry(int packed)
    {
        var registry = new PdfObjectRegistry();
        var root = registry.Add(new PdfDictionary().Set(PdfName.Type, PdfName.Catalog));
        for (var n = 2; n <= packed; n++)
            registry.Add(new PdfInteger(n));

        var ms = new MemoryStream();
        var writer = new PdfWriter(ms);
        writer.WriteAscii("%PDF-2.0\n"u8);
        var xref = registry.WriteAllCompressed(writer, packed + 1, packed + 2);
        xref.WriteXRefStream(writer, packed + 2, root, infoRef: null, documentId: default);
        writer.Flush();
        return ms.ToArray();
    }

    private static byte[] SaveTagged()
    {
        using var doc = new PdfDocument { Tagged = true, UseObjectStreams = true };
        doc.AddPage();
        var root = new PdfStructElem("Document");
        for (var i = 0; i < Elements; i++)
            root.AddChild(new PdfStructElem("P"));
        doc.RegisterStructElem(root);
        var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // ── Reading the bytes ────────────────────────────────────────────────────

    private sealed record Parsed(int[] W, byte[] Rows, int ObjectStream, List<int> Header);

    private static void AssertEntriesMatchHeader(Parsed file, int packed)
    {
        Assert.Equal(packed, file.Header.Count);
        var rowSize = file.W.Sum();
        var wrong = new List<string>();
        for (var index = 0; index < file.Header.Count; index++)
        {
            var row = file.Header[index] * rowSize;
            var type = Field(file.Rows, row, file.W[0]);
            var container = Field(file.Rows, row + file.W[0], file.W[1]);
            var third = Field(file.Rows, row + file.W[0] + file.W[1], file.W[2]);
            if (type != 2 || container != file.ObjectStream || third != index)
                wrong.Add($"object {file.Header[index]}: {type} {container} {third}, index {index}");
        }

        Assert.Empty(wrong.Take(5));
    }

    private static long Field(byte[] rows, int at, int width)
    {
        long value = 0;
        for (var i = 0; i < width; i++)
            value = (value << 8) | rows[at + i];
        return value;
    }

    private static Parsed Parse(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var startxref = int.Parse(StartXref().Match(text).Groups[1].Value, CultureInfo.InvariantCulture);
        var (w, rows) = XrefStream(pdf, startxref);

        var type = text.IndexOf("/Type /ObjStm", StringComparison.Ordinal);
        var header = text.LastIndexOf(" 0 obj", type, StringComparison.Ordinal);
        var number = int.Parse(
            text.AsSpan(text.LastIndexOf('\n', header) + 1, header - text.LastIndexOf('\n', header) - 1),
            CultureInfo.InvariantCulture);
        var dictionary = text[type..text.IndexOf("stream\n", type, StringComparison.Ordinal)];
        var count = Entry(dictionary, "N");
        var body = Inflate(pdf, text, type);
        var pairs = Encoding.ASCII.GetString(body, 0, Entry(dictionary, "First"))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2 * count, pairs.Length);

        var members = Enumerable.Range(0, count)
            .Select(i => int.Parse(pairs[2 * i], CultureInfo.InvariantCulture))
            .ToList();
        return new Parsed(w, rows, number, members);
    }

    private static (int[] W, byte[] Rows) XrefStream(byte[] pdf, int offset)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var w = Widths().Match(text, offset);
        var widths = Enumerable.Range(1, 3)
            .Select(i => int.Parse(w.Groups[i].Value, CultureInfo.InvariantCulture))
            .ToArray();
        return (widths, Inflate(pdf, text, offset));
    }

    private static int Entry(string dictionary, string key)
        => int.Parse(
            Regex.Match(dictionary, "/" + key + @"\s+(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);

    /// <summary>The decoded data of the first stream at or after <paramref name="from"/>.</summary>
    private static byte[] Inflate(byte[] pdf, string text, int from)
    {
        var length = text.LastIndexOf("/Length ", text.IndexOf("stream\n", from, StringComparison.Ordinal), StringComparison.Ordinal);
        var digits = Regex.Match(text[length..(length + 24)], @"\d+").Value;
        var start = text.IndexOf("stream\n", from, StringComparison.Ordinal) + "stream\n".Length;
        using var compressed = new MemoryStream(pdf, start, int.Parse(digits, CultureInfo.InvariantCulture));
        using var inflater = new ZLibStream(compressed, CompressionMode.Decompress);
        var decoded = new MemoryStream();
        inflater.CopyTo(decoded);
        return decoded.ToArray();
    }

    [GeneratedRegex(@"startxref\n(\d+)\n%%EOF\n$")]
    private static partial Regex StartXref();

    [GeneratedRegex(@"/W \[\s*(\d+)\s+(\d+)\s+(\d+)\s*\]")]
    private static partial Regex Widths();

    [GeneratedRegex(@"^\s*P \(block\)", RegexOptions.Multiline)]
    private static partial Regex ParagraphLine();
}
