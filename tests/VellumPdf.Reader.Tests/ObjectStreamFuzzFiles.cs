// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using static VellumPdf.Reader.Tests.ObjectStreamFiles;

namespace VellumPdf.Reader.Tests;

/// <summary>The files of <see cref="ObjectStreamMemoFuzzTests"/>, one per seed.</summary>
internal static class ObjectStreamFuzzFiles
{
    private const int Objects = 12;

    private enum Mode { None, Rc4, Aes128, EmbeddedFilesOnly, Aes256WithAesV2 }

    private static readonly Dictionary<string, (string Encrypt, string Id, byte[] FileKey)> _fixtures = [];

    internal static (byte[] File, (int Number, bool AsStream)[] Requests, int MaxDiagnostics, int MaxDepth) Case(int seed)
    {
        var random = new Random(seed);
        var file = RandomFile(random, (Mode)(seed % 5));
        var requests = Enumerable.Range(0, 30)
            .Select(_ => (Number: 10 + random.Next(Objects), AsStream: random.Next(4) == 0))
            .ToArray();
        var cap = random.Next(2) == 0 ? 1 : 50;
        var depth = random.Next(3) switch { 0 => 100, 1 => 4, _ => 3 };
        return (file, requests, cap, depth);
    }

    private static (string Encrypt, string Id, byte[] FileKey) Fixture(string name)
    {
        lock (_fixtures)
        {
            if (!_fixtures.TryGetValue(name, out var fixture))
                _fixtures[name] = fixture = EncryptionOf(name);
            return fixture;
        }
    }

    private static byte[] RandomFile(Random random, Mode mode)
    {
        var file = new ObjectStreamFiles();
        var (encrypt, id, key) = mode switch
        {
            Mode.Rc4 => Fixture("enc-rc4-128.pdf"),
            Mode.Aes128 or Mode.EmbeddedFilesOnly => Fixture("enc-aes-128.pdf"),
            Mode.Aes256WithAesV2 => Fixture("enc-aes-256-r6.pdf"),
            _ => ("", "", []),
        };
        if (mode == Mode.Aes256WithAesV2)
            encrypt = encrypt.Replace("/CF <<", "/CF <</Old <</CFM /AESV2 /Length 16 >> ", StringComparison.Ordinal);
        if (mode is Mode.EmbeddedFilesOnly or Mode.Aes256WithAesV2)
        {
            var named = mode == Mode.EmbeddedFilesOnly ? "StdCF" : "Old";
            encrypt = encrypt.Replace("/StmF /StdCF", $"/StmF /Identity /EFF /{named}", StringComparison.Ordinal);
        }

        if (mode != Mode.None)
            file.Encrypt(encrypt, id);
        int Number() => 10 + random.Next(Objects);
        int Generation() => random.Next(5) == 0 ? random.Next(3) : 0;
        string Reference() => $"{Number()} {Generation()} R";

        // Offsets that lead to each object's header: its own, those in the padding before it, and one
        // inside its number, where the header reads as a different object.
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

            starts.Add((at + padding.Length + 1, number));

            var generation = Generation();
            var value = random.Next(12) switch
            {
                0 => random.Next(40).ToString(),
                1 => "/FlateDecode",
                2 => "foo",
                3 => "<</A " + Reference() + ">>",
                4 => "[[1 2]",
                5 or 6 => $"<</Length {Reference()}>>\nstream\nabc\n" + (random.Next(5) == 0 ? "" : "endstream"),
                _ => null,
            };
            if (value is not null)
                file.Add($"{number} {generation} obj\n{value}\nendobj\n");
            else
                Container(number, generation);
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
            // A generation above 65535 is read as unknown, so the header's own is then the authority.
            var inRow = random.Next(12) switch { 0 or 1 => 1 + random.Next(2), 2 => 70_000, _ => 0 };
            file.Rows[number] = (1, offset, inRow);
        }

        return file.Build();

        void Container(int number, int generation)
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
            var type = mode != Mode.None && random.Next(2) == 0 ? "/EmbeddedFile" : "/ObjStm";
            var dictionary = $"/N {(random.Next(8) == 0 ? "-1" : (members + (random.Next(8) / 7)).ToString())}/First {header.Length}";
            if (random.Next(3) == 0)
                dictionary += "/Filter " + (random.Next(3) == 0 ? "[" + Reference() + " 7]" : Reference());
            if (random.Next(5) == 0)
                dictionary += "/DecodeParms " + Reference();
            var content = Latin(header.ToString() + body);
            content = mode switch
            {
                Mode.Rc4 => Rc4(ObjectKey(key, number, generation, aes: false), content),
                Mode.Aes128 => Aes(ObjectKey(key, number, generation, aes: true), content),
                Mode.EmbeddedFilesOnly or Mode.Aes256WithAesV2 when type == "/EmbeddedFile" =>
                    Aes(ObjectKey(key, number, generation, aes: true), content),
                _ => content,
            };
            dictionary += "/Length " + (random.Next(2) == 0 ? content.Length.ToString() : Reference());
            file.RawStream($"{number} {generation} obj", $"/Type{type}{dictionary}", content);
        }
    }

    // ISO 32000-1 §7.6.2, Algorithm 1.
    private static byte[] ObjectKey(byte[] fileKey, int number, int generation, bool aes)
    {
        byte[] input =
        [
            .. fileKey, (byte)number, (byte)(number >> 8), (byte)(number >> 16), (byte)generation, (byte)(generation >> 8),
            .. aes ? "sAlT"u8 : ""u8,
        ];
        return MD5.HashData(input)[..Math.Min(fileKey.Length + 5, 16)];
    }

    private static byte[] Aes(byte[] key, byte[] data)
    {
        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = key;
        var iv = new byte[16];
        return [.. iv, .. aes.EncryptCbc(data, iv)];
    }

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        var s = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        for (int i = 0, k = 0; i < 256; i++)
        {
            k = (k + s[i] + key[i % key.Length]) & 255;
            (s[i], s[k]) = (s[k], s[i]);
        }

        var result = new byte[data.Length];
        for (int n = 0, i = 0, j = 0; n < data.Length; n++)
        {
            i = (i + 1) & 255;
            j = (j + s[i]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
            result[n] = (byte)(data[n] ^ s[(s[i] + s[j]) & 255]);
        }

        return result;
    }
}
