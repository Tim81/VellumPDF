// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text.RegularExpressions;
using VellumPdf.Core;
using static VellumPdf.Reader.Tests.ObjectStreamFiles;

namespace VellumPdf.Reader.Tests;

/// <summary>
/// #633: what may be shared and replayed. Each file is asked in more than one order, and the reader
/// with its memos must answer as the reader without them does.
/// </summary>
public sealed class ObjectStreamKeyTests
{
    // Two cross-reference entries, 3 with generation 0 and 4 with generation 1, lead to the object
    // stream "9 0 obj". Member 20 is read through 3 and member 21 through 4.
    private const string Head = "20 0 21 3 ";
    private const string Members = "11 22 ";

    public static TheoryData<string, bool> Routes => new()
    {
        // The route by which the container gets its crypt filter, and whether that route's method
        // derives a key from the generation, so that 21 must be refused.
        { "StmF", true },
        { "StmF, /Crypt later in the array", true },
        { "StmF RC4", true },
        { "/Crypt name", true },
        { "/Crypt first in an array", true },
        { "indirect /Filter", true },
        { "/EFF, direct /Type", true },
        { "/EFF, indirect /Type", true },
        { "V5, /Crypt names AESV2", true },
        { "V5, /EFF names AESV2", true },
        { "Identity /Crypt filter", false },
        { "/StmF Identity", false },
        { "/F, an external file", false },
        { "/EncryptMetadata false, the container is /Metadata", false },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public void A_container_is_shared_between_generations_only_where_its_method_allows(string route, bool refused)
    {
        var file = Aliased(route);
        foreach (var order in new int[][] { [20, 21, 20, 21], [21, 20, 21, 20] })
        {
            var expected = Answers(file, order, memos: false, out _);
            var actual = Answers(file, order, memos: true, out var loads);

            Assert.Equal(expected, actual);
            Assert.Equal("int 11", actual[Array.IndexOf(order, 20)]);
            Assert.Equal(!refused, actual[Array.IndexOf(order, 21)] == "int 22");
            if (!refused)
                Assert.Equal(1, loads);
        }
    }

    [Theory]
    [InlineData("enc-aes-128.pdf", 2)]
    [InlineData("enc-aes-256-r6.pdf", 1)]
    public void A_failure_before_any_method_was_picked_is_keyed_by_the_widest_answer(string fixture, int expectedLoads)
    {
        // /F leads to an object that does not parse, so the load fails while the method is being
        // picked. It is shared between generations only where no filter of the
        // document derives a key from them.
        var (encrypt, id, _) = EncryptionOf(fixture);
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        file.Obj(32, "foo");
        var bytes = Finish(file, "/Type/ObjStm/F 32 0 R", Latin(Head + Members));

        var actual = Answers(bytes, [20, 21], memos: true, out var loads);

        Assert.Equal(Answers(bytes, [20, 21], memos: false, out _), actual);
        Assert.Contains("'foo'", actual[0]);
        Assert.Equal(expectedLoads, loads);
    }

    [Theory]
    [InlineData("/StmF /Identity", "", 1)]
    [InlineData("/StmF /StdCF", "", 2)]
    [InlineData("/StmF /StdCF", "/Filter/Crypt", 1)]
    public void A_load_that_fails_is_keyed_by_the_method_it_picked(string stmF, string filter, int expectedLoads)
    {
        // /N is one more than the header holds, so the load fails after the body has been read.
        var (encrypt, id, key) = EncryptionOf("enc-aes-128.pdf");
        encrypt = encrypt.Replace("/StmF /StdCF", stmF, StringComparison.Ordinal);
        var plain = Latin(Head + Members);
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        var at = file.Position;
        var body = stmF == "/StmF /StdCF" && filter.Length == 0 ? AesV2(key, plain) : plain;
        file.RawStream("9 0 obj", $"/Type/ObjStm/N 9/First {Head.Length}{filter}/Length {body.Length}", body);
        file.Rows[3] = (1, at, 0);
        file.Rows[4] = (1, at, 1);
        file.Rows[20] = (2, 3, 0);
        file.Rows[21] = (2, 4, 1);
        var bytes = file.Build();

        var actual = Answers(bytes, [20, 21], memos: true, out var loads);

        Assert.Equal(Answers(bytes, [20, 21], memos: false, out _), actual);
        Assert.Equal(expectedLoads, loads);
    }

    [Fact]
    public void A_decryption_that_fails_is_keyed_by_the_method_it_picked()
    {
        // AES-256 refuses a body that is not whole blocks. Its key does not use the generation, though
        // the document also declares an AESV2 filter, so the refusal is shared.
        var (encrypt, id, _) = EncryptionOf("enc-aes-256-r6.pdf");
        encrypt = encrypt.Replace("/CF <<", "/CF <</Old <</CFM /AESV2 /Length 16 >> ", StringComparison.Ordinal);
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        var bytes = Finish(file, "/Type/ObjStm", new byte[33]);

        var actual = Answers(bytes, [20, 21], memos: true, out var loads);

        Assert.Equal(Answers(bytes, [20, 21], memos: false, out _), actual);
        Assert.Contains("AES-CBC", actual[0]);
        Assert.Equal(1, loads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_cross_reference_stream_that_is_a_container_is_read_as_it_stands(bool ownRowLeadsToIt)
    {
        // An older cross-reference stream, reached by /Prev, that is an object stream as well. With
        // /W [0 1 0] each byte of it is a row's type, and the bytes are the header and the members.
        // It is exempt from encryption where the row of the number in its header, 9, leads to it.
        var (encrypt, id, _) = EncryptionOf("enc-aes-128.pdf");
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        var at = file.Position;
        var body = Latin(Head + Members);
        file.RawStream(
            "9 0 obj",
            $"/Type/XRef/Size 6000/Root 1 0 R/W[0 1 0]/Index[5000 {body.Length}]/N 2/First {Head.Length}/Length {body.Length}",
            body);
        file.Rows[3] = (1, at, 0);
        file.Rows[4] = (1, at, 1);
        file.Rows[9] = (1, ownRowLeadsToIt ? at : 0, 0);
        file.Rows[20] = (2, 3, 0);
        file.Rows[21] = (2, 4, 1);
        file.TrailerExtra += $"/Prev {at}";
        var bytes = file.Build();

        foreach (var order in new int[][] { [20, 21, 20], [21, 20, 21] })
        {
            var actual = Answers(bytes, order, memos: true, out var loads);

            Assert.Equal(Answers(bytes, order, memos: false, out _), actual);
            Assert.Equal(ownRowLeadsToIt, actual[Array.IndexOf(order, 20)] == "int 11");
            Assert.Equal(ownRowLeadsToIt, actual[Array.IndexOf(order, 21)] == "int 22");
            if (ownRowLeadsToIt)
                Assert.Equal(1, loads);
        }
    }

    // ── what a hit reads ──

    [Theory]
    [InlineData("]")]
    [InlineData("9 x")]
    public void The_header_of_an_entry_is_read_no_further_than_its_first_bad_token(string start)
    {
        var file = PlainAt(100, _ => 0, start + new string(' ', 100_000) + "\n");

        using var reader = PdfReader.Open(file, new PdfReaderOptions());
        var outcomes = Enumerable.Range(10, 100).Select(n => Ask(reader, n)).ToArray();

        Assert.Single(outcomes.Distinct());
        Assert.InRange(reader.Work.HeaderBytes, 1, 100 * 16);
    }

    // ── the depth a replayed container failure reached ──

    [Fact]
    public void A_replayed_container_failure_keeps_the_depth_the_enclosing_run_had_reached()
    {
        var file = new ObjectStreamFiles();
        void Raw(int number, int inHeader, string dictionary, string body)
        {
            file.Rows[number] = (1, file.Position, 0);
            file.RawStream($"{inHeader} 0 obj", dictionary, Latin(body));
        }

        for (var i = 0; i < 40; i++)
            Raw(50 + i, 1050 + i, i == 39 ? "" : $"/Length {51 + i} 0 R", "abc");
        Raw(4, 4, "/Type/ObjStm/N 1/First 5/Length 8", "20 x foo");
        file.Rows[20] = (2, 4, 0);
        Raw(3, 3, "/Type/ObjStm/N 1/First 5/Length 50 0 R/Filter 20 0 R", "30 0 1");
        file.Rows[30] = (2, 3, 0);
        for (var i = 0; i < 70; i++)
            Raw(200 + i, 200 + i, $"/Length {(i == 69 ? 30 : 201 + i)} 0 R", "abc");
        var bytes = file.Build();

        var actual = Answers(bytes, [20, 30, 200], memos: true, out _);

        Assert.Equal(Answers(bytes, [20, 30, 200], memos: false, out _), actual);
        Assert.Contains("nested deeper than 100", actual[2]);
    }

    // ── what is silent only until another object is cached ──

    public static TheoryData<int[], int> GenerationOrders => new()
    {
        { [5, 7, 5], 100 },
        { [5, 7, 5, 5], 1 },
        { [20, 7, 20], 100 },
    };

    [Theory]
    [MemberData(nameof(GenerationOrders))]
    public void A_reference_with_another_generation_is_reported_once_its_target_is_cached(int[] order, int cap)
    {
        // The row of object 7 has a generation above 65535, which is read as unknown, so the header
        // alone says it: a reference "7 5 R" answers null in silence until object 7 is cached.
        var file = new ObjectStreamFiles();
        file.Obj(7, "3");
        file.Rows[7] = file.Rows[7] with { Field3 = 70_000 };
        file.Rows[5] = (1, file.Position, 0);
        file.RawStream("9 0 obj", "/Length 7 5 R", Latin("abc"));
        file.Rows[3] = (1, file.Position, 0);
        file.RawStream("3 0 obj", "/Type/ObjStm/N 1/First 5/Length 7 5 R", Latin("20 x foo"));
        file.Rows[20] = (2, 3, 0);
        var bytes = file.Build();

        var actual = Transcript(bytes, order, cap, memos: true);

        Assert.Equal(Transcript(bytes, order, cap, memos: false), actual);
        Assert.Contains(cap == 1 ? "Suppressed 2" : "ObjectGenerationMismatch#7", actual);
    }

    // ── helpers ──

    private static string Transcript(byte[] file, int[] order, int cap, bool memos)
    {
        using var reader = PdfReader.Open(file, ReaderLimits.Defaults with { MaxDiagnostics = cap, DisableResolveMemos = !memos });
        var answers = order.Select(n => Ask(reader, n)).ToArray();
        return string.Join("; ", answers) + " | " + string.Join("; ", reader.Diagnostics.Select(d =>
            d.Code == PdfReaderDiagnosticCode.DiagnosticsSuppressed
                ? "Suppressed " + d.Message.Split(' ')[0]
                : $"{d.Code}#{d.ObjectNumber} {d.Message}"));
    }

    private static string[] Answers(byte[] file, int[] order, bool memos, out int loads)
    {
        using var reader = PdfReader.Open(file, new PdfReaderOptions { Password = "u" });
        if (!memos)
            typeof(PdfDocumentReader)
                .GetField("_limits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .SetValue(reader, ReaderLimits.Defaults with { DisableResolveMemos = true });
        var before = reader.Work.ContainerLoads;
        var answers = order.Select(n => Ask(reader, n)).ToArray();
        loads = reader.Work.ContainerLoads - before;
        return answers;
    }

    private static string Ask(PdfDocumentReader reader, int number)
    {
        try
        {
            return reader.Resolve(number) switch
            {
                null => "null",
                PdfInteger i => "int " + i.Value,
                var other => other.GetType().Name,
            };
        }
        catch (InvalidDataException e)
        {
            return e.Message + "|" + (e.InnerException?.GetType().Name ?? "none");
        }
    }

    private static byte[] Aes(byte[] key, byte[] data)
    {
        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = key;
        var iv = new byte[16];
        return [.. iv, .. aes.EncryptCbc(data, iv)];
    }

    // ISO 32000-1 §7.6.2, Algorithm 1, for object 9 generation 0.
    private static byte[] AesV2(byte[] fileKey, byte[] data)
    {
        var digest = MD5.HashData([.. fileKey, 9, 0, 0, 0, 0, .. "sAlT"u8]);
        return Aes(digest[..Math.Min(fileKey.Length + 5, 16)], data);
    }

    private static byte[] Finish(ObjectStreamFiles file, string dictionary, byte[] body)
    {
        var at = file.Position;
        file.RawStream("9 0 obj", $"{dictionary}/N 2/First {Head.Length}/Length {body.Length}", body);
        file.Rows[3] = (1, at, 0);
        file.Rows[4] = (1, at, 1);
        file.Rows[20] = (2, 3, 0);
        file.Rows[21] = (2, 4, 1);
        return file.Build();
    }

    private static byte[] Aliased(string route)
    {
        var fixture = route == "StmF RC4" ? "enc-rc4-128.pdf"
            : route.StartsWith("V5", StringComparison.Ordinal) ? "enc-aes-256-r6.pdf"
            : route.StartsWith("/EncryptMetadata", StringComparison.Ordinal) ? "enc-aes-128-cleartextmd.pdf"
            : "enc-aes-128.pdf";
        var (encrypt, id, key) = EncryptionOf(fixture);
        var file = new ObjectStreamFiles(pages: false);
        // The exemption goes by the number in the header, 9, which both entries lead to.
        file.Obj(1, "<</Type/Catalog/Metadata 9 0 R>>");
        file.Obj(30, "/Crypt");
        file.Obj(31, "/EmbeddedFile");

        var plain = Latin(Head + Members);
        var dictionary = "/Type/ObjStm";
        var method = "StdCF";
        var body = fixture == "enc-aes-128.pdf" ? AesV2(key, plain) : null;
        if (route.StartsWith("V5", StringComparison.Ordinal))
        {
            encrypt = encrypt.Replace("/CF <<", "/CF <</Old <</CFM /AESV2 /Length 16 >> ", StringComparison.Ordinal);
            body = AesV2(key, plain);
            method = "Old";
        }

        var identity = !route.StartsWith("StmF", StringComparison.Ordinal)
            && !route.StartsWith("/EncryptMetadata", StringComparison.Ordinal);
        if (identity)
            encrypt = Regex.Replace(encrypt, @"/StmF /\w+", "/StmF /Identity");

        switch (route)
        {
            case "StmF":
                break;
            case "StmF, /Crypt later in the array":
                body = AesV2(key, Flate(plain));
                dictionary += "/Filter[/FlateDecode/Crypt]";
                break;
            case "StmF RC4":
                body = HandBuiltEncryptedDocuments.Encrypt(fixture, "u", 9, 0, plain);
                break;
            case "/Crypt name" or "V5, /Crypt names AESV2":
                dictionary += $"/Filter/Crypt/DecodeParms<</Name/{method}>>";
                break;
            case "/Crypt first in an array":
                dictionary += $"/Filter[/Crypt]/DecodeParms[<</Name/{method}>>]";
                break;
            case "indirect /Filter":
                dictionary += $"/Filter 30 0 R/DecodeParms<</Name/{method}>>";
                break;
            case "/EFF, direct /Type" or "V5, /EFF names AESV2":
                encrypt = encrypt.Replace("/StmF /Identity", $"/StmF /Identity /EFF /{method}", StringComparison.Ordinal);
                dictionary = "/Type/EmbeddedFile";
                break;
            case "/EFF, indirect /Type":
                encrypt = encrypt.Replace("/StmF /Identity", $"/StmF /Identity /EFF /{method}", StringComparison.Ordinal);
                dictionary = "/Type 31 0 R";
                break;
            case "Identity /Crypt filter":
                body = plain;
                dictionary += "/Filter/Crypt";
                break;
            case "/F, an external file":
                encrypt = encrypt.Replace("/StmF /Identity", "/StmF /StdCF", StringComparison.Ordinal);
                body = plain;
                dictionary += "/F (elsewhere)";
                break;
            case "/StmF Identity" or "/EncryptMetadata false, the container is /Metadata":
                body = plain;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(route));
        }

        file.Encrypt(encrypt, id);
        return Finish(file, dictionary, body!);
    }
}
