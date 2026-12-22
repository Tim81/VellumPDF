// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using static VellumPdf.Reader.Tests.ObjectStreamFiles;

namespace VellumPdf.Reader.Tests;

/// <summary>
/// #633: small random files in which entries, object streams, /Filter, /DecodeParms and /Length point
/// at each other, asked in random order. Every answer and every diagnostic must be the same with and
/// without what the reader remembers. The seeds are fixed, so a failure reproduces.
/// </summary>
public sealed class ObjectStreamMemoFuzzTests
{
    private const int Files = 4_000;
    private const int Objects = 12;

    [Fact]
    public void Remembering_resolves_changes_no_answer_and_no_diagnostic()
    {
        var differing = new List<int>();
        for (var seed = 0; seed < Files; seed++)
        {
            var random = new Random(seed);
            var file = RandomFile(random);
            var requests = Enumerable.Range(0, 30)
                .Select(_ => (Number: 10 + random.Next(Objects), AsStream: random.Next(4) == 0))
                .ToArray();
            var limits = ReaderLimits.Defaults with
            {
                MaxDiagnostics = random.Next(2) == 0 ? 1 : 50,
                MaxResolveDepth = random.Next(3) switch { 0 => 100, 1 => 4, _ => 3 },
            };

            if (Transcript(file, requests, limits with { DisableResolveMemos = true })
                != Transcript(file, requests, limits))
            {
                differing.Add(seed);
            }
        }

        Assert.True(differing.Count == 0, $"{differing.Count} files differ, first seeds {string.Join(", ", differing.Take(10))}");
    }

    private static string Transcript(byte[] file, (int Number, bool AsStream)[] requests, ReaderLimits limits)
    {
        var text = new StringBuilder();
        try
        {
            using var reader = PdfReader.Open(file, limits);
            foreach (var (number, asStream) in requests)
            {
                text.Append(number).Append(asStream ? "s=" : "=").Append(Answer(reader, number, asStream)).Append('\n');
                foreach (var d in reader.Diagnostics)
                    text.Append(d.Code).Append('#').Append(d.ObjectNumber).Append(' ').Append(d.Message).Append(';');
                text.Append('\n');
            }
        }
        catch (InvalidDataException e)
        {
            text.Append("open: ").Append(e.Message);
        }

        return text.ToString();
    }

    private static string Answer(PdfDocumentReader reader, int number, bool asStream)
    {
        try
        {
            if (asStream)
            {
                return reader.ResolveStream(number) is { } s
                    ? $"stream {s.ObjectNumber} {s.Generation} {Text(s.Dictionary)}"
                    : "null";
            }

            return reader.Resolve(number) is { } value ? Text(value) : "null";
        }
        catch (InvalidDataException e)
        {
            return $"refused {e.Message} [{e.InnerException?.GetType().Name}: {e.InnerException?.Message}]";
        }

        static string Text(PdfObject value) => value.GetType() == typeof(PdfNull) ? "PdfNull" : Serialise(value);
    }

    private static byte[] RandomFile(Random random)
    {
        var file = new ObjectStreamFiles();
        int Number() => 10 + random.Next(Objects);
        int Generation() => random.Next(5) == 0 ? random.Next(3) : 0;
        string Reference() => $"{Number()} {Generation()} R";

        // Offsets that lead to each object's header: its own, and those in the padding before it.
        var starts = new List<(int Offset, int Number)>();
        for (var i = 0; i < Objects; i++)
        {
            var number = 10 + i;
            var at = file.Position;
            var padding = random.Next(6) switch { 0 => "   ", 1 => "%c\n ", 2 => "000", _ => "" };
            file.Add(padding);
            for (var k = 0; k <= padding.Length; k++)
            {
                if (padding[..k] is not "%" and not "%c")
                    starts.Add((at + k, number));
            }

            var generation = Generation();
            var value = random.Next(12) switch
            {
                0 => random.Next(40).ToString(),
                1 => "/FlateDecode",
                2 => "foo",
                3 => "<</A " + Reference() + ">>",
                4 => "[[1 2]",
                5 or 6 => $"<</Length {Reference()}>>\nstream\nabc\n" + (random.Next(5) == 0 ? "" : "endstream"),
                _ => RandomContainer(),
            };
            file.Add($"{number} {generation} obj\n{value}\nendobj\n");
        }

        for (var i = 0; i < Objects; i++)
        {
            var number = 10 + i;
            var own = starts.Where(s => s.Number == number).ToList();
            var k = random.Next(10);
            if (k < 4)
            {
                file.Rows[number] = (2, Number(), 0);
                continue;
            }

            var (offset, _) = k < 6 ? starts[random.Next(starts.Count)] : own[random.Next(own.Count)];
            file.Rows[number] = (1, offset, random.Next(6) == 0 ? 1 + random.Next(2) : 0);
        }

        return file.Build();

        string RandomContainer()
        {
            var members = 1 + random.Next(3);
            var header = new StringBuilder();
            var body = new StringBuilder();
            for (var k = 0; k < members; k++)
            {
                header.Append($"{Number()} {body.Length} ");
                body.Append(random.Next(8) switch
                {
                    0 => "/Nope ",
                    1 => "foo ",
                    2 => "[[1 ",
                    3 => "<</B 1>> ",
                    4 => "null ",
                    5 => "[/ASCIIHexDecode 5] ",
                    6 => "2 0 R ",
                    _ => random.Next(30) + " ",
                });
            }

            if (random.Next(6) == 0)
                header.Append("x ");
            var dictionary = $"/N {(random.Next(8) == 0 ? "-1" : (members + (random.Next(8) / 7)).ToString())}/First {header.Length}";
            if (random.Next(3) == 0)
                dictionary += "/Filter " + (random.Next(3) == 0 ? "[" + Reference() + " 7]" : Reference());
            if (random.Next(5) == 0)
                dictionary += "/DecodeParms " + Reference();
            dictionary += "/Length " + (random.Next(2) == 0 ? (header.Length + body.Length).ToString() : Reference());
            return $"<</Type/ObjStm{dictionary}>>\nstream\n{header}{body}\nendstream";
        }
    }
}
