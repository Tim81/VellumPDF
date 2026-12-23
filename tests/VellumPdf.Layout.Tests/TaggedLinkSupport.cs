// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VellumPdf.Layout.Tests;

/// <summary>What a saved file says about its tagged links, read back from the bytes.</summary>
internal sealed class TaggedLinkSupport
{
    private readonly Dictionary<int, string> _objects = [];

    internal TaggedLinkSupport(byte[] pdf)
    {
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(pdf), @"(?<n>\d+) 0 obj\n(?<body>.*?)\nendobj", RegexOptions.Singleline))
            _objects[int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture)] = m.Groups["body"].Value;
    }

    // Every stream of the file, inflated where it is compressed.
    internal static string Streams(byte[] pdf)
    {
        var all = new StringBuilder();
        foreach (Match m in Regex.Matches(
            Encoding.Latin1.GetString(pdf), @"(?<!end)stream\r?\n(?<data>.*?)\r?\nendstream", RegexOptions.Singleline))
        {
            var data = Encoding.Latin1.GetBytes(m.Groups["data"].Value);
            if (data.Length > 1 && data[0] == 0x78)
            {
                using var inflate = new System.IO.Compression.ZLibStream(
                    new MemoryStream(data), System.IO.Compression.CompressionMode.Decompress);
                using var plain = new MemoryStream();
                inflate.CopyTo(plain);
                data = plain.ToArray();
            }

            all.Append(Encoding.Latin1.GetString(data)).Append('\n');
        }

        return all.ToString();
    }

    internal string this[int number] => _objects[number];

    internal int RootNumber() => _objects.Single(o => o.Value.Contains("/Type /StructTreeRoot", StringComparison.Ordinal)).Key;

    /// <summary>The object numbers of the link annotations, in file order.</summary>
    internal List<int> Annotations() =>
        [.. _objects.Where(o => o.Value.Contains("/Subtype /Link", StringComparison.Ordinal)).Select(o => o.Key).Order()];

    /// <summary>The object numbers of the Link structure elements, in file order.</summary>
    internal List<int> LinkElements() => Elements("Link");

    internal List<int> Elements(string type) =>
        [.. _objects.Where(o => Regex.IsMatch(o.Value, $@"/Type /StructElem\b") && Regex.IsMatch(o.Value, $@"/S /{type}\b"))
            .Select(o => o.Key).Order()];

    /// <summary>
    /// The kids of an element: "mcid" for marked content, "obj:n" for the annotation an object
    /// reference names, and the structure type for a child element.
    /// </summary>
    internal List<string> Kids(int element)
    {
        var body = _objects[element];
        var k = body.IndexOf("/K ", StringComparison.Ordinal);
        var found = new List<string>();
        foreach (Match m in Regex.Matches(
            body[k..], @"<<\s*/Type /OBJR.*?/Obj (?<obj>\d+) 0 R.*?>>|<<\s*/Type /MCR.*?>>|(?<ref>\d+) 0 R|(?<=[\[\s])(?<mcid>\d+)(?=[\]\s])|/[A-Z]\w*", RegexOptions.Singleline))
        {
            if (m.Value is "/P" or "/Pg") break;
            if (m.Groups["obj"].Success) found.Add("obj:" + m.Groups["obj"].Value);
            else if (m.Value.Contains("/MCR", StringComparison.Ordinal)) found.Add("mcid");
            else if (m.Groups["ref"].Success)
                found.Add(Regex.Match(_objects[int.Parse(m.Groups["ref"].Value, CultureInfo.InvariantCulture)], @"/S /(\w+)").Groups[1].Value);
            else if (m.Groups["mcid"].Success) found.Add("mcid");
        }

        return found;
    }

    /// <summary>The decoded /Contents of an annotation, or null.</summary>
    internal string? Contents(int annotation)
    {
        var body = _objects[annotation];
        var hex = Regex.Match(body, @"/Contents <(?<h>[0-9A-Fa-f]*)>");
        if (hex.Success) return Decode(Convert.FromHexString(hex.Groups["h"].Value));
        var at = body.IndexOf("/Contents (", StringComparison.Ordinal);
        if (at < 0) return null;
        var bytes = new List<byte>();
        for (var i = at + "/Contents (".Length; i < body.Length && body[i] != ')'; i++)
        {
            var c = body[i];
            if (c == '\\')
            {
                c = body[++i];
                if (c is >= '0' and <= '7')
                {
                    var value = 0;
                    for (var d = 0; d < 3 && i < body.Length && body[i] is >= '0' and <= '7'; d++, i++)
                        value = (value * 8) + (body[i] - '0');
                    i--;
                    c = (char)value;
                }
                else
                {
                    c = c switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f', _ => c };
                }
            }

            bytes.Add((byte)c);
        }

        return Decode([.. bytes]);
    }

    private static string Decode(byte[] bytes) =>
        bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2) : Encoding.Latin1.GetString(bytes);

    internal double[] Rect(int annotation) => Numbers(annotation, "Rect");

    internal double[] QuadPoints(int annotation) => Numbers(annotation, "QuadPoints");

    /// <summary>The number of quads an annotation covers: one when it writes no /QuadPoints.</summary>
    internal int Quads(int annotation) => QuadPoints(annotation) is { Length: > 0 } q ? q.Length / 8 : 1;

    private double[] Numbers(int number, string key)
    {
        var m = Regex.Match(_objects[number], $@"/{key} \[(?<v>[^\]]*)\]");
        return m.Success
            ? [.. m.Groups["v"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture))]
            : [];
    }
}
