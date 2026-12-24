// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Reflection;
using System.Text;
using VellumPdf.Core;

namespace VellumPdf.Reader.Tests;

/// <summary>
/// Hand-built files with cross-reference streams, for the shapes #633 names: several cross-reference
/// entries that lead to the same bytes, and object streams or objects that fail to load.
/// </summary>
internal sealed class ObjectStreamFiles
{
    private readonly MemoryStream _file = new();

    /// <summary>Cross-reference rows by object number: type, second field, third field.</summary>
    internal SortedDictionary<int, (int Type, long Field2, int Field3)> Rows { get; } = [];

    /// <summary>Extra entries for the cross-reference stream's dictionary, for /Encrypt and /ID.</summary>
    internal string TrailerExtra { get; set; } = "";

    internal ObjectStreamFiles(bool pages = true)
    {
        Add("%PDF-1.7\n");
        if (pages)
        {
            Obj(1, "<</Type/Catalog/Pages 2 0 R>>");
            Obj(2, "<</Type/Pages/Kids[]/Count 0>>");
        }
    }

    internal int Position => (int)_file.Position;

    internal static byte[] Latin(string s) => Encoding.Latin1.GetBytes(s);

    internal static byte[] Flate(byte[] data)
    {
        var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }

    internal void Add(string text) => _file.Write(Latin(text));

    internal void Obj(int number, string value)
    {
        Rows[number] = (1, Position, 0);
        Add($"{number} 0 obj\n{value}\nendobj\n");
    }

    internal void Stream(int number, string dictionary, byte[] body)
    {
        Rows[number] = (1, Position, 0);
        Add($"{number} 0 obj\n<<{dictionary}/Length {body.Length}>>\nstream\n");
        _file.Write(body);
        Add("\nendstream\nendobj\n");
    }

    /// <summary>A stream whose dictionary is written as given, /Length included.</summary>
    internal void RawStream(string header, string dictionary, byte[] body)
    {
        Add($"{header}\n<<{dictionary}>>\nstream\n");
        _file.Write(body);
        Add("\nendstream\nendobj\n");
    }

    internal byte[] Build(bool breakStartXref = false)
    {
        var xref = Rows.Keys.Max() + 1;
        Rows[xref] = (1, Position, 0);
        Rows[0] = (0, 0, 65535);
        var table = new MemoryStream();
        for (var i = 0; i <= xref; i++)
        {
            var (type, a, b) = Rows.TryGetValue(i, out var row) ? row : (0, 0L, 0);
            table.Write(
                [(byte)type, (byte)(a >> 24), (byte)(a >> 16), (byte)(a >> 8), (byte)a, (byte)(b >> 16), (byte)(b >> 8), (byte)b]);
        }

        var rows = Flate(table.ToArray());
        var offset = Position;
        Add($"{xref} 0 obj\n<</Type/XRef/Size {xref + 1}/W[1 4 3]/Root 1 0 R{TrailerExtra}/Filter/FlateDecode/Length {rows.Length}>>\nstream\n");
        _file.Write(rows);
        Add($"\nendstream\nendobj\nstartxref\n{(breakStartXref ? 7 : offset)}\n%%EOF\n");
        return _file.ToArray();
    }

    /// <summary>One container, object 3, with members 10 onwards at the given offsets.</summary>
    internal static byte[] Container(
        string members, int[] offsets, bool flate = false, Func<byte[], byte[]>? mangle = null,
        string extra = "", string? header = null, int? count = null)
    {
        var file = new ObjectStreamFiles();
        var head = header ?? string.Concat(offsets.Select((o, i) => $"{10 + i} {o} "));
        var body = Latin(head + members);
        if (flate)
            body = Flate(body);
        if (mangle is not null)
            body = mangle(body);
        file.Stream(3, $"/Type/ObjStm/N {count ?? offsets.Length}/First {head.Length}{(flate ? "/Filter/FlateDecode" : "")}{extra}", body);
        for (var i = 0; i < offsets.Length; i++)
            file.Rows[10 + i] = (2, 3, i);
        return file.Build();
    }

    /// <summary><paramref name="count"/> entries, objects 10 onwards, at <paramref name="offsetOf"/> into <paramref name="text"/>.</summary>
    internal static byte[] PlainAt(int count, Func<int, int> offsetOf, string text)
    {
        var file = new ObjectStreamFiles();
        var start = file.Position;
        file.Add(text);
        for (var i = 0; i < count; i++)
            file.Rows[10 + i] = (1, start + offsetOf(i), 0);
        return file.Build();
    }

    /// <summary>
    /// <paramref name="count"/> container numbers (1000 onwards) that all lead to one object stream of
    /// about 1 MiB decoded, member 2000 + i in container 1000 + i.
    /// </summary>
    /// <param name="count">How many container numbers.</param>
    /// <param name="badHeader">Whether the header ends in a pair that is not two integers.</param>
    /// <param name="before">Written in front of the container's header: white space or zeros.</param>
    /// <param name="step">How far apart the entries' offsets are: 0 for one shared offset.</param>
    /// <param name="generation">The generation in entry i.</param>
    internal static byte[] AliasedContainers(
        int count, bool badHeader, string before = "", int step = 0, Func<int, int>? generation = null)
    {
        var file = new ObjectStreamFiles();
        var head = string.Concat(Enumerable.Range(0, count).Select(i => $"{2000 + i} {2 * i} ")) + (badHeader ? "x y " : "");
        var body = Flate(Latin(head + string.Concat(Enumerable.Repeat("1 ", count)) + new string(' ', 1 << 20)));
        var start = file.Position;
        file.Add(before);
        file.RawStream(
            "9 0 obj",
            $"/Type/ObjStm/N {(badHeader ? count + 1 : count)}/First {head.Length}/Filter/FlateDecode/Length {body.Length}",
            body);
        for (var i = 0; i < count; i++)
        {
            file.Rows[1000 + i] = (1, start + (i * step), generation?.Invoke(i) ?? 0);
            file.Rows[2000 + i] = (2, 1000 + i, i);
        }

        return file.Build();
    }

    // ── Documents encrypted under a committed fixture's key ──

    internal static string Serialise(PdfObject value) => value switch
    {
        PdfDictionary d => "<<" + string.Concat(d.Entries.Select(kv => "/" + kv.Key.Value + " " + Serialise(kv.Value) + " ")) + ">>",
        PdfArray a => "[" + string.Join(" ", Enumerable.Range(0, a.Count).Select(i => Serialise(a[i]))) + "]",
        PdfName n => "/" + n.Value,
        PdfReal r => r.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        PdfNull => "null",
        PdfInteger i => i.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        PdfBoolean b => ReferenceEquals(b, PdfBoolean.True) ? "true" : "false",
        PdfLiteralString s => "<" + Convert.ToHexString(s.Bytes.Span) + ">",
        PdfHexString h => "<" + Convert.ToHexString(h.Bytes.Span) + ">",
        PdfIndirectReference r => $"{r.ObjectNumber} {r.Generation} R",
        _ => throw new InvalidOperationException(value.GetType().Name),
    };

    /// <summary>A fixture's /Encrypt dictionary, /ID and file key, so that a hand-built file authenticates with "u".</summary>
    internal static (string Encrypt, string Id, byte[] FileKey) EncryptionOf(string fixture)
    {
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(fixture)
            ?? throw new InvalidOperationException($"Embedded fixture '{fixture}' not found.");
        var bytes = new MemoryStream();
        resource.CopyTo(bytes);
        using var reader = PdfReader.Open(bytes.ToArray(), new PdfReaderOptions { Password = "u" });
        var entry = reader.Trailer.Get(new PdfName("Encrypt"))!;
        var dictionary = entry is PdfIndirectReference r ? (PdfDictionary)reader.Resolve(r)! : (PdfDictionary)entry;
        var key = (byte[])typeof(PdfDocumentReader)
            .GetField("_fileKey", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(reader)!;
        return (Serialise(dictionary), Serialise(reader.Trailer.Get(new PdfName("ID"))!), (byte[])key.Clone());
    }

    internal void Encrypt(string dictionary, string id)
    {
        Obj(6, dictionary);
        TrailerExtra = $"/Encrypt 6 0 R/ID {id}";
    }
}
