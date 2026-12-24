// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using VellumPdf.Core;
using static VellumPdf.Reader.Tests.ObjectStreamFiles;

namespace VellumPdf.Reader.Tests;

/// <summary>
/// #633: a container or object that fails, and several cross-reference entries that lead to the same
/// bytes, are parsed and decoded once. Every expected outcome here is what the reader gave before that
/// (main at dbf64dcc): only the work changes. Work is pinned by counts and by per-thread allocation,
/// never by a clock.
/// </summary>
public sealed class ObjectStreamBoundsTests
{
    private const string TooDeep =
        "Malformed PDF: indirect-object resolution nested deeper than 100 (cyclic or pathologically chained /Filter or /Length references).";

    private const string Nesting = "PDF object nesting exceeds 256 levels; aborting to prevent stack overflow.";
    private const string BadPair = "Unexpected keyword 'x' where a PDF object was expected.";

    private static readonly string _kxx = string.Concat(Enumerable.Repeat("/Kxx [1 2 3 4 5 6 7 8 9 0] ", 200));

    // "value", "null", or "message|inner exception type" for a refusal.
    private static string Ask(PdfDocumentReader reader, int number)
    {
        try
        {
            return reader.Resolve(number) switch
            {
                null => "null",
                PdfInteger i => "int " + i.Value,
                PdfDictionary d => $"dict({d.Entries.Count})",
                var other => other.GetType().Name,
            };
        }
        catch (InvalidDataException e)
        {
            return e.Message + "|" + (e.InnerException?.GetType().Name ?? "none");
        }
    }

    private static List<string> AskAll(PdfDocumentReader reader, int from, int count) =>
        [.. Enumerable.Range(from, count).Select(n => Ask(reader, n))];

    private static string Diagnostics(PdfDocumentReader reader) => string.Join(
        "; ",
        reader.Diagnostics.Select(d => d.Code == PdfReaderDiagnosticCode.DiagnosticsSuppressed
            ? "Suppressed " + d.Message.Split(' ')[0]
            : $"{d.Code}#{d.ObjectNumber}"));

    private static PdfDocumentReader Open(byte[] file, string? password = null) =>
        PdfReader.Open(file, new PdfReaderOptions { Password = password });

    // ── a container that fails is loaded once ──

    [Theory]
    [InlineData(10, false)]
    [InlineData(100, false)]
    [InlineData(1000, false)]
    [InlineData(100, true)]
    public void A_container_with_a_bad_header_is_loaded_once(int members, bool flate)
    {
        var head = string.Concat(Enumerable.Range(0, members).Select(i => $"{10 + i} 0 ")) + "x y ";
        var file = Container(
            new string(' ', flate ? 4 << 20 : 8), new int[members], flate, header: head, count: members + 1);

        using var reader = Open(file);
        var outcomes = AskAll(reader, 10, members);

        Assert.All(outcomes, o => Assert.Equal(BadPair + "|none", o));
        Assert.Equal(1, reader.Work.ContainerLoads);
    }

    [Fact]
    public void A_container_with_corrupt_Flate_data_is_loaded_once_and_keeps_the_inner_exception()
    {
        var file = Container(
            "<</A 1>>", new int[100], flate: true,
            mangle: b => [.. b[..2], 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF]);

        using var reader = Open(file);
        var outcomes = AskAll(reader, 10, 100);

        Assert.All(outcomes, o => Assert.Equal("FlateDecode: failed to decompress stream body.|InvalidDataException", o));
        Assert.Equal(1, reader.Work.ContainerLoads);
    }

    [Fact]
    public void A_container_with_bad_AES_padding_is_loaded_once_and_keeps_the_inner_exception()
    {
        var (encrypt, id, _) = EncryptionOf("enc-aes-128.pdf");
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        file.Stream(3, "/Type/ObjStm/N 50/First 4", new byte[48]);
        for (var i = 0; i < 50; i++)
            file.Rows[10 + i] = (2, 3, i);

        using var reader = Open(file.Build(), "u");
        var outcomes = AskAll(reader, 10, 50);

        Assert.All(outcomes, o => Assert.Equal(
            "AES-CBC decryption failed: the key length is not a legal AES key size, or the ciphertext has invalid PKCS#7 padding.|CryptographicException",
            o));
        Assert.Equal(1, reader.Work.ContainerLoads);
    }

    // ── a member that fails is parsed once ──

    [Fact]
    public void Members_at_one_failing_offset_are_parsed_once()
    {
        var file = Container(new string('[', 300), new int[100]);

        using var reader = Open(file);
        var outcomes = AskAll(reader, 10, 100);

        Assert.All(outcomes, o => Assert.Equal(Nesting + "|none", o));
        // The shared value is the first thing in the file to fail, so the throwing parser reads it.
        Assert.Equal(0, reader.Work.Recognitions);
        Assert.Equal(1, reader.Work.MemberParses);
    }

    // ── nothing is read twice until something has failed to parse ──

    [Fact]
    public void A_file_without_damage_has_no_value_checked_before_it_is_built()
    {
        // Another reader's damaged file may not change what this one does.
        using (var damaged = Open(Container("[ >>", [0])))
            Assert.EndsWith("|none", Ask(damaged, 10), StringComparison.Ordinal);

        var file = new ObjectStreamFiles();
        file.Obj(10, "<</A [1 2]>>");
        file.Obj(11, "[<</B 2>>]");
        file.Stream(3, "/Type/ObjStm/N 2/First 10", Latin("20 0 21 8 <</C 3>>[4 5]"));
        file.Rows[20] = (2, 3, 0);
        file.Rows[21] = (2, 3, 1);
        using var reader = Open(file.Build());

        foreach (var number in (int[])[10, 11, 20, 21])
            Assert.DoesNotContain("|", Ask(reader, number), StringComparison.Ordinal);

        Assert.Equal(0, reader.Work.Recognitions);
        Assert.Equal(1, reader.Work.ContainerLoads);
        Assert.Equal(2, reader.Work.MemberParses);
        Assert.True(reader.Work.PlainParses >= 2);
    }

    [Theory]
    [InlineData(30, false)] // a plain object
    [InlineData(10, false)] // an object-stream member
    [InlineData(12, false)] // a member of a container that does not parse
    [InlineData(30, true)] // with nothing remembered, the failure still counts
    [InlineData(10, true)]
    [InlineData(12, true)]
    public void After_the_first_parse_failure_each_array_or_dictionary_is_checked(int first, bool memosOff)
    {
        var file = new ObjectStreamFiles();
        file.Stream(3, "/Type/ObjStm/N 1/First 5", Latin("10 0 [ >>"));
        file.Rows[10] = (2, 3, 0);
        file.Obj(4, "<</A >>>>");
        file.Rows[12] = (2, 4, 0);
        file.Obj(30, "[ >>");
        file.Obj(31, "<</A [ >>");
        file.Obj(32, "<</B [[<</C [1]>>]]>>"); // checked once, not again at each level
        file.Obj(33, "7");
        file.Obj(34, "[ >>");
        using var reader = PdfReader.Open(
            file.Build(), ReaderLimits.Defaults with { DisableResolveMemos = memosOff }, password: null);
        var atOpen = reader.Work.Recognitions;

        Assert.EndsWith("|none", Ask(reader, first), StringComparison.Ordinal);
        Assert.Equal(atOpen, reader.Work.Recognitions);

        Assert.EndsWith("|none", Ask(reader, 31), StringComparison.Ordinal);
        Assert.Equal(atOpen + 1, reader.Work.Recognitions);
        Assert.Equal("dict(1)", Ask(reader, 32));
        Assert.Equal(atOpen + 2, reader.Work.Recognitions);
        Assert.Equal("int 7", Ask(reader, 33));
        Assert.Equal(atOpen + 2, reader.Work.Recognitions);
        // Objects that parsed since the failure do not clear it.
        Assert.EndsWith("|none", Ask(reader, 34), StringComparison.Ordinal);
        Assert.Equal(atOpen + 3, reader.Work.Recognitions);
    }

    // ── entries that lead to the same bytes share one load ──

    [Theory]
    [InlineData("", 0)]
    [InlineData("                                                                                                    ", 1)]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000", 1)]
    public void Container_numbers_that_lead_to_one_object_stream_load_it_once(string before, int step)
    {
        foreach (var badHeader in new[] { true, false })
        {
            var file = AliasedContainers(100, badHeader, before, step);

            using var reader = Open(file);
            var outcomes = AskAll(reader, 2000, 100);

            Assert.All(outcomes, o => Assert.Equal(badHeader ? BadPair + "|none" : "int 1", o));
            Assert.Equal(1, reader.Work.ContainerLoads);
        }
    }

    [Fact]
    public void A_shared_failure_names_the_container_asked_for_and_its_own_offset()
    {
        var file = new ObjectStreamFiles();
        var start = file.Position;
        file.Add("     9 0 obj\n[1]\nendobj\n");
        file.Rows[3] = (1, start, 0);
        file.Rows[4] = (1, start + 3, 0);
        file.Rows[10] = (2, 3, 0);
        file.Rows[11] = (2, 4, 0);

        using var reader = Open(file.Build());

        Assert.Equal($"Object stream 3 at offset {start} is not a stream object.|none", Ask(reader, 10));
        Assert.Equal($"Object stream 4 at offset {start + 3} is not a stream object.|none", Ask(reader, 11));
        Assert.Equal(1, reader.Work.ContainerLoads);
    }

    [Theory]
    [InlineData(' ')]
    [InlineData('0')]
    public void Plain_entries_that_lead_to_one_object_parse_it_once(char filler)
    {
        var file = PlainAt(1000, i => i, new string(filler, 1000) + $"9 0 obj\n<<{_kxx}>>\nendobj\n");

        using var reader = Open(file);
        var outcomes = AskAll(reader, 10, 1000);

        Assert.All(outcomes, o => Assert.Equal("null", o));
        Assert.Equal(1000, reader.Diagnostics.Count(d => d.Code == PdfReaderDiagnosticCode.ObjectHeaderMismatch));
        // Object 2 is the page tree, resolved by nothing here; the one parse is object 9's.
        Assert.Equal(1 + 1, reader.Work.PlainParses);
    }

    [Fact]
    public void A_stream_without_endstream_shared_by_many_entries_is_parsed_once()
    {
        var file = AliasedStreamWithoutEnd(1000);
        using var reader = Open(file);
        var before = reader.Work.PlainParses;
        var outcomes = AskAll(reader, 3, 1000);

        Assert.All(outcomes, o => Assert.StartsWith("Could not find 'endstream' marker after stream", o));
        Assert.Equal(1, reader.Work.PlainParses - before);
    }

    [Theory]
    [InlineData("enc-256-cleartextmd.pdf", 100)]
    public void Generations_do_not_split_the_load_where_no_key_uses_them(string fixture, int count)
    {
        var (encrypt, id, key) = EncryptionOf(fixture);
        var head = string.Concat(Enumerable.Range(0, count).Select(i => $"{2000 + i} {2 * i} "));
        using var aes = Aes.Create();
        aes.Key = key;
        var iv = new byte[16];
        var body = iv.Concat(aes.EncryptCbc(Flate(Latin(head + string.Concat(Enumerable.Repeat("1 ", count)))), iv)).ToArray();

        using var reader = Open(EncryptedAliases(encrypt, id, head.Length, body, count), "u");
        var outcomes = AskAll(reader, 2000, count);

        Assert.All(outcomes, o => Assert.Equal("int 1", o));
        Assert.Equal(1, reader.Work.ContainerLoads);
    }

    [Fact]
    public void Generations_do_not_split_the_load_of_an_unencrypted_or_Identity_container()
    {
        using (var reader = Open(AliasedContainers(100, badHeader: false, generation: i => i)))
        {
            Assert.All(AskAll(reader, 2000, 100), o => Assert.Equal("int 1", o));
            Assert.Equal(1, reader.Work.ContainerLoads);
        }

        var (encrypt, id, _) = EncryptionOf("enc-aes-128.pdf");
        var identity = System.Text.RegularExpressions.Regex.Replace(encrypt, @"/StmF /\w+", "/StmF /Identity");
        var head = string.Concat(Enumerable.Range(0, 100).Select(i => $"{2000 + i} {2 * i} "));
        var body = Flate(Latin(head + string.Concat(Enumerable.Repeat("1 ", 100))));
        using (var reader = Open(EncryptedAliases(identity, id, head.Length, body, 100), "u"))
        {
            Assert.All(AskAll(reader, 2000, 100), o => Assert.Equal("int 1", o));
            Assert.Equal(1, reader.Work.ContainerLoads);
        }
    }

    [Fact]
    public void Generations_keep_their_own_load_under_an_RC4_key()
    {
        var (encrypt, id, _) = EncryptionOf("enc-rc4-128.pdf");
        const int count = 20;
        var head = string.Concat(Enumerable.Range(0, count).Select(i => $"{2000 + i} {2 * i} "));
        var body = HandBuiltEncryptedDocuments.Encrypt(
            "enc-rc4-128.pdf", "u", 9, 0, Flate(Latin(head + string.Concat(Enumerable.Repeat("1 ", count)))));

        using var reader = Open(EncryptedAliases(encrypt, id, head.Length, body, count), "u");
        var outcomes = AskAll(reader, 2000, count);

        // Only generation 0's key reads the body; every other generation is refused, as before.
        Assert.Equal("int 1", outcomes[0]);
        Assert.All(outcomes.Skip(1), o => Assert.StartsWith("FlateDecode", o));
        Assert.Equal(count, reader.Work.ContainerLoads);
    }

    private static byte[] EncryptedAliases(string encrypt, string id, int first, byte[] body, int count)
    {
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        var at = file.Position;
        file.RawStream("9 0 obj", $"/Type/ObjStm/N {count}/First {first}/Filter/FlateDecode/Length {body.Length}", body);
        for (var i = 0; i < count; i++)
        {
            file.Rows[1000 + i] = (1, at, i);
            file.Rows[2000 + i] = (2, 1000 + i, i);
        }

        return file.Build();
    }

    private static byte[] AliasedStreamWithoutEnd(int count)
    {
        // A classic cross-reference table: nothing after object 9 holds the word the scan looks for.
        var file = new MemoryStream();
        void Add(string s) => file.Write(Latin(s));
        Add("%PDF-1.4\n");
        var catalog = file.Position;
        Add("1 0 obj\n<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
        var pages = file.Position;
        Add("2 0 obj\n<</Type/Pages/Kids[]/Count 0>>\nendobj\n");
        var shared = file.Position;
        Add($"9999 0 obj\n<<{_kxx}/Length 5>>\nstream\nabcde\n");
        var xref = file.Position;
        Add($"xref\n0 {count + 3}\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \n");
        for (var i = 0; i < count; i++)
            Add($"{shared:D10} 00000 n \n");
        Add($"trailer\n<</Size {count + 3}/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF\n");
        return file.ToArray();
    }

    // ── allocation ──

    public static TheoryData<string, int> Ceilings => new()
    {
        // Bytes per request at N = 1,000 (100 for S5a). About 1.6 times or more the figure measured with
        // the memos (net10.0 Release): 907, 210,920, 892, 695. Without them: 74,881, 20,998,860,
        // 212,800, 212,027.
        { "S1", 2_400 },
        { "S5a", 340_000 },
        { "S6", 2_400 },
        { "S7", 1_000 },
        // #617: after a document's first parse failure, a value that does not parse is refused before
        // anything is built. S2: members at distinct offsets of one run that nests too deep. S15:
        // distinct such objects. About 1.6 times or more the figure measured; built every time, each
        // cost about 75,000. S8, ten entries for one such object, is the first failure, built once,
        // and nine replays: 8,108 measured, which is that one build spread over ten.
        { "S2", 3_000 },
        { "S8", 13_000 },
        { "S15", 3_000 },
        // Distinct object streams after a first failure. H: the header is 300 '[', 3,459 B measured
        // (about 76,000 with the header's parser unchecked). HFlate: the same compressed, 70,119 B,
        // most of it the decoder's 64 KiB read buffer (about 143,000 unchecked). D: the stream's own
        // dictionary holds the run, 2,011 B.
        { "H", 6_000 },
        { "HFlate", 110_000 },
        { "D", 3_000 },
    };

    private static (byte[] File, int From, int Count) Shape(string shape, int members) => shape switch
    {
        "S1" => (Container(new string('[', 300), new int[members]), 10, members),
        "S5a" => (Container(
            new string(' ', 4 << 20), new int[100], flate: true,
            header: string.Concat(Enumerable.Range(0, 100).Select(i => $"{10 + i} 0 ")) + "x y ", count: 101), 10, 100),
        "S6" => (AliasedStreamWithoutEnd(members), 3, members),
        "S7" => (PlainAt(members, _ => 0, $"9 0 obj\n<<{_kxx}>>\nendobj\n"), 10, members),
        "S2" => (Container(new string('[', 1300), [.. Enumerable.Range(0, members)]), 10, members),
        "S8" => (PlainAt(10, _ => 0, "9 0 obj\n" + new string('[', 300) + "\nendobj\n"), 10, 10),
        "S15" => (DistinctDeep(members), 10, members),
        "H" => (DamagedStreams(members, DamagedHeader(flate: false)), 9, members + 1),
        "HFlate" => (DamagedStreams(members, DamagedHeader(flate: true)), 9, members + 1),
        "D" => (DamagedStreams(members, (file, number) => file.Add($"{number} 0 obj\n<</A " + new string('[', 300) + "\nendobj\n")), 9, members + 1),
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    private static Action<ObjectStreamFiles, int> DamagedHeader(bool flate)
    {
        var head = new string('[', 300);
        var body = flate ? Flate(Latin(head)) : Latin(head);
        var filter = flate ? "/Filter/FlateDecode" : "";
        return (file, number) => file.RawStream(
            $"{number} 0 obj", $"/Type/ObjStm/N 1/First {head.Length}{filter}/Length {body.Length}", body);
    }

    // Object 9 does not parse and is asked first. Objects 10 onwards are each the one member of an
    // object stream of its own that does not load.
    private static byte[] DamagedStreams(int count, Action<ObjectStreamFiles, int> container)
    {
        var file = new ObjectStreamFiles();
        file.Obj(9, "[ >>");
        for (var i = 0; i < count; i++)
        {
            var number = 10 + count + i;
            file.Rows[number] = (1, file.Position, 0);
            container(file, number);
            file.Rows[10 + i] = (2, number, 0);
        }

        return file.Build();
    }

    private static byte[] DistinctDeep(int count)
    {
        var file = new ObjectStreamFiles();
        for (var i = 0; i < count; i++)
        {
            file.Rows[10 + i] = (1, file.Position, 0);
            file.Add($"{10 + i} 0 obj\n" + new string('[', 300) + "\nendobj\n");
        }

        return file.Build();
    }

    // Allocation of asking every object once on a fresh reader; the smallest of three runs.
    private static long Allocated(byte[] file, int from, int count)
    {
        var best = long.MaxValue;
        for (var run = 0; run < 4; run++)
        {
            using var reader = Open(file);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < count; i++)
                Ask(reader, from + i);
            if (run > 0)
                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        return best;
    }

    [Theory]
    [MemberData(nameof(Ceilings))]
    public void Allocation_per_request_stays_under_its_ceiling(string shape, int ceiling)
    {
        var (file, from, count) = Shape(shape, 1000);

        var perRequest = Allocated(file, from, count) / count;

        TestContext.Current.TestOutputHelper?.WriteLine($"{shape}: {perRequest} B per request");
        Assert.True(perRequest <= ceiling, $"{shape}: {perRequest} B per request, ceiling {ceiling}");
    }

    // #617's two files, in bytes allocated per byte of input. 2.3.3 allocated 1,077 to 6,533 for the
    // shared offset and about 220 for the distinct objects. The first value that fails is built in
    // full, about 75,000 bytes for one nested past 256 levels as these are, which is most of the figure where the file is small: 118 for S1 and
    // 25 for S15 at 10 members.
    [Theory]
    [InlineData("S1", 10, 190)]
    [InlineData("S1", 100, 160)]
    [InlineData("S1", 1000, 160)]
    [InlineData("S15", 10, 40)]
    [InlineData("S15", 1000, 10)]
    public void Allocation_per_input_byte_stays_under_its_ceiling(string shape, int members, int ceiling)
    {
        var (file, from, count) = Shape(shape, members);

        var perByte = (double)Allocated(file, from, count) / file.Length;

        TestContext.Current.TestOutputHelper?.WriteLine($"{shape} at {members}: {perByte:F1} B per input byte");
        Assert.True(perByte <= ceiling, $"{shape} at {members}: {perByte:F1} B per input byte");
    }

    // The issue's pin: the figure does not grow with the number of members. On 2.3.3 the shared
    // offset's figure at 1,000 was 6.1 times the one at 10.
    [Theory]
    [InlineData("S1")]
    [InlineData("S15")]
    public void Allocation_per_input_byte_does_not_grow_with_the_number_of_members(string shape)
    {
        var (few, from, count) = Shape(shape, 10);
        var (many, manyFrom, manyCount) = Shape(shape, 1000);

        var atTen = (double)Allocated(few, from, count) / few.Length;
        var atThousand = (double)Allocated(many, manyFrom, manyCount) / many.Length;

        TestContext.Current.TestOutputHelper?.WriteLine($"{shape}: {atTen:F1} at 10, {atThousand:F1} at 1,000");
        Assert.True(atThousand <= 1.5 * atTen, $"{shape}: {atThousand:F1} at 1,000 against {atTen:F1} at 10");
    }

    // ── a refusal costs no parse, and says what it said ──

    public static TheoryData<string, string> Refusals
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var (value, message) in ScanModeParserTests.RefusalTexts)
            {
                if (value.StartsWith('[') || value.StartsWith("<<", StringComparison.Ordinal))
                    data.Add(value, message);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public void A_damaged_member_or_object_is_refused_with_the_parsers_message_and_without_a_parse(
        string value, string message)
    {
        // Object 20 fails first, which is what has the reader check the values after it.
        var packed = new ObjectStreamFiles();
        packed.Obj(20, "[ >>");
        packed.Stream(3, "/Type/ObjStm/N 1/First 5", Latin("10 0 " + value));
        packed.Rows[10] = (2, 3, 0);
        using (var reader = Open(packed.Build()))
        {
            Assert.EndsWith("|none", Ask(reader, 20), StringComparison.Ordinal);
            Assert.Equal(message + "|none", Ask(reader, 10));
            Assert.Equal(0, reader.Work.MemberParses);
        }

        // The same value as a plain object, where the message's offsets count from the file's start.
        var file = new ObjectStreamFiles();
        file.Obj(20, "[ >>");
        var at = file.Position;
        file.Rows[10] = (1, at, 0);
        file.Add("10 0 obj\n" + value);
        var bytes = file.Build();
        using var plain = Open(bytes);
        Assert.EndsWith("|none", Ask(plain, 20), StringComparison.Ordinal);
        var parses = plain.Work.PlainParses;
        var reason = Ask(plain, 10);

        // Where the value runs on to the end of the file, the file's own bytes change the reason.
        var expected = Throwing(bytes, at);
        Assert.Equal(expected + "|none", reason);
        Assert.Equal(parses, plain.Work.PlainParses);
    }

    private static string Throwing(byte[] file, int at)
    {
        try
        {
            new PdfObjectParser(file, at).ParseIndirectObject();
            return "parsed";
        }
        catch (InvalidDataException e)
        {
            return e.Message;
        }
    }

    public static TheoryData<string> HeaderFaults
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var (value, _) in ScanModeParserTests.RefusalTexts)
                data.Add(value);
            // Faults that only a header can have: what is read is not a pair of usable integers.
            foreach (var value in (string[])["1.5 0", "-1 0", "4294967297 0", "/A 0", "(a) 0", "[1] 0", "<</A 1>> 0", "10", "10 [ >>"])
                data.Add(value);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(HeaderFaults))]
    public void A_damaged_header_is_refused_the_same_way_once_it_is_checked(string header)
    {
        var file = new ObjectStreamFiles();
        file.Obj(20, "[ >>");
        file.Stream(3, $"/Type/ObjStm/N 1/First {header.Length}", Latin(header));
        file.Rows[10] = (2, 3, 0);
        var bytes = file.Build();
        using var asMain = Open(bytes);
        var expected = Ask(asMain, 10);
        using var reader = Open(bytes);
        Assert.EndsWith("|none", Ask(reader, 20), StringComparison.Ordinal);
        var before = reader.Work.Recognitions;

        Assert.Equal(expected, Ask(reader, 10));

        // Work.Recognitions counts the header parser's checks, not those of the stream's dictionary.
        // The header is checked once where an array or a dictionary stands first, or second after
        // the whole number "10".
        var value = header.StartsWith("10 ", StringComparison.Ordinal) ? header[3..] : header;
        var checkedInHeader = value.StartsWith('[') || value.StartsWith("<<", StringComparison.Ordinal) ? 1 : 0;
        Assert.Equal(before + checkedInHeader, reader.Work.Recognitions);
    }

    // ── guards and depth: the answer may not depend on what is remembered ──

    // Objects 100 to 98 + links are streams whose /Length names the next; the last names target.
    private static byte[] Chain(int target, Action<ObjectStreamFiles> tail, int links)
    {
        var file = new ObjectStreamFiles();
        tail(file);
        for (var i = 0; i < links; i++)
        {
            file.Rows[100 + i] = (1, file.Position, 0);
            file.Add($"{100 + i} 0 obj\n<</Length {(i == links - 1 ? target : 101 + i)} 0 R>>\nstream\nabc\nendstream\nendobj\n");
        }

        return file.Build();
    }

    private static void ContainerOf50(ObjectStreamFiles file, string head)
    {
        file.Obj(7, "14");
        file.Rows[3] = (1, file.Position, 0);
        file.Add($"3 0 obj\n<</Type/ObjStm/N 1/First 5/Length 7 0 R>>\nstream\n{head}<</A 1>>\nendstream\nendobj\n");
        file.Rows[50] = (2, 3, 0);
    }

    [Fact]
    public void A_container_that_trips_the_cycle_guard_is_refused_the_same_way_every_time()
    {
        var file = new ObjectStreamFiles();
        file.Rows[3] = (1, file.Position, 0);
        file.Add("3 0 obj\n<</Type/ObjStm/N 1/First 5/Length 10 0 R>>\nstream\n10 0 <</A 1>>\nendstream\nendobj\n");
        file.Rows[10] = (2, 3, 0);

        using var reader = Open(file.Build());

        const string cycle = "Malformed PDF: object stream 3 is defined in terms of itself.|none";
        Assert.Equal(cycle, Ask(reader, 10));
        Assert.Equal(cycle, Ask(reader, 10));
    }

    [Fact]
    public void A_refusal_caused_by_depth_is_not_remembered()
    {
        using var reader = Open(Chain(50, f => ContainerOf50(f, "50 0 "), 99));

        Assert.Equal(TooDeep + "|none", Ask(reader, 100));
        Assert.Equal("dict(1)", Ask(reader, 50));
    }

    [Fact]
    public void A_remembered_alias_answer_is_not_used_where_the_run_would_be_too_deep()
    {
        var file = Chain(
            50,
            f =>
            {
                f.Rows[51] = (1, f.Position, 0);
                f.Obj(8, "3");
                f.Rows[50] = (1, f.Position, 0);
                f.Add("9 0 obj\n<</Length 51 0 R>>\nstream\nabc\nendstream\nendobj\n");
            },
            99);

        using var reader = Open(file);

        Assert.Equal("null", Ask(reader, 50));
        Assert.Equal(TooDeep + "|none", Ask(reader, 100));
    }

    [Fact]
    public void A_remembered_container_failure_is_not_used_where_the_run_would_be_too_deep()
    {
        var file = Chain(
            50,
            f =>
            {
                f.Obj(7, "[foo]");
                f.Rows[3] = (1, f.Position, 0);
                f.Add("3 0 obj\n<</Type/ObjStm/N 1/First 5/Length 7 0 R>>\nstream\n50 0 <</A 1>>\nendstream\nendobj\n");
                f.Rows[50] = (2, 3, 0);
            },
            99);

        using var reader = Open(file);

        Assert.Equal("Unexpected keyword 'foo' where a PDF object was expected.|none", Ask(reader, 50));
        Assert.Equal(TooDeep + "|none", Ask(reader, 100));
    }

    [Theory]
    [InlineData(98, "dict(1)")]
    [InlineData(99, TooDeep + "|none")]
    public void A_shared_container_is_not_used_where_loading_it_would_be_too_deep(int links, string deep)
    {
        var file = Chain(
            50,
            f =>
            {
                f.Obj(9, "14");
                f.Rows[7] = f.Rows[9]; // /Length 7 0 R answers null, so it is asked again on every load
                f.Rows[3] = (1, f.Position, 0);
                f.Add("3 0 obj\n<</Type/ObjStm/N 2/First 10/Length 7 0 R>>\nstream\n50 0 51 0 <</A 1>>\nendstream\nendobj\n");
                f.Rows[4] = f.Rows[3];
                f.Rows[50] = (2, 4, 0);
                f.Rows[51] = (2, 3, 1);
            },
            links);

        using var reader = Open(file);

        Assert.Equal("dict(1)", Ask(reader, 51));
        Assert.Equal(deep, Ask(reader, 100));
    }

    // ── what changes during the constructor ──

    [Fact]
    public void A_container_loaded_before_authentication_is_not_reused_after_it()
    {
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Stream(4, "/Type/ObjStm/N 1/First 5", Latin("20 0 128"));
        file.Rows[20] = (2, 4, 0);
        file.Encrypt(
            HandBuiltEncryptedDocuments.Rc4EncryptDict.Replace("/Length 128", "/Length 20 0 R", StringComparison.Ordinal),
            $"[<{Convert.ToHexString(HandBuiltEncryptedDocuments.Id0)}><{Convert.ToHexString(HandBuiltEncryptedDocuments.Id0)}>]");

        using var reader = Open(file.Build(), "u");

        Assert.StartsWith("Unexpected keyword", Ask(reader, 20));
    }

    [Fact]
    public void A_container_loaded_before_authentication_is_not_shared_through_another_number_after_it()
    {
        // Object 4 is read in clear while /Encrypt is resolved. Container number 5 leads to the same
        // bytes and holds /Root: it is loaded again with the key, which does not fit clear text.
        var file = new ObjectStreamFiles(pages: false);
        file.Stream(4, "/Type/ObjStm/N 2/First 10", Latin("20 0 30 4 128 <</Type/Catalog>>"));
        file.Rows[5] = file.Rows[4];
        file.Rows[20] = (2, 4, 0);
        file.Rows[30] = (2, 5, 1);
        file.Encrypt(
            HandBuiltEncryptedDocuments.Rc4EncryptDict.Replace("/Length 128", "/Length 20 0 R", StringComparison.Ordinal),
            $"[<{Convert.ToHexString(HandBuiltEncryptedDocuments.Id0)}><{Convert.ToHexString(HandBuiltEncryptedDocuments.Id0)}>]");
        var bytes = file.Build();

        var rootIsMember30 = Encoding.Latin1.GetString(bytes).Replace("/Root 1 0 R", "/Root 30 0 R", StringComparison.Ordinal);

        Assert.Throws<InvalidDataException>(() => Open(Latin(rootIsMember30), "u").Dispose());
    }

    [Fact]
    public void A_container_loaded_before_the_catalog_is_known_is_not_shared_after_it()
    {
        // /EncryptMetadata false, and container 3 is also the catalog's /Metadata stream: before the
        // catalog is known it is decrypted, afterwards it is read as it stands.
        var (encrypt, id, key) = EncryptionOf("enc-256-cleartextmd.pdf");
        const string head = "1 0 20 34 ";
        var members = "<</Type/Catalog/Metadata 3 0 R>> ".PadRight(34) + "<</A 1>>";
        using var aes = Aes.Create();
        aes.Key = key;
        var iv = new byte[16];
        var body = iv.Concat(aes.EncryptCbc(Latin(head + members), iv)).ToArray();
        var file = new ObjectStreamFiles(pages: false);
        file.Encrypt(encrypt, id);
        file.Stream(3, $"/Type/ObjStm/N 2/First {head.Length}", body);
        file.Rows[4] = file.Rows[3];
        file.Rows[1] = (2, 3, 0);
        file.Rows[20] = (2, 4, 1);

        using var reader = Open(file.Build(), "u");

        Assert.Equal("Unexpected end of input; expected a PDF object.|none", Ask(reader, 20));
    }

    // ── suppressed diagnostics are counted as before ──

    private static readonly PdfReaderOptions _capOne = new() { MaxDiagnostics = 1 };

    [Fact]
    public void A_replayed_container_failure_is_counted_again_once_the_cap_is_full()
    {
        var file = new ObjectStreamFiles();
        file.Stream(3, "/Type/ObjStm/N 1/First 5/Filter/Nope", Latin("10 0 1"));
        file.Rows[10] = (2, 3, 0);
        file.Rows[50] = file.Rows[1];

        using var reader = PdfReader.Open(file.Build(), _capOne);
        foreach (var n in new[] { 50, 10, 10, 10 })
            Ask(reader, n);

        Assert.Equal("ObjectHeaderMismatch#50; Suppressed 3", Diagnostics(reader));
        Assert.Equal(1, reader.Work.ContainerLoads);
    }

    [Fact]
    public void A_nested_load_that_stays_cached_is_not_counted_again()
    {
        var file = new ObjectStreamFiles();
        file.Rows[3] = (1, file.Position, 0);
        file.Add("3 0 obj\n<</Type/ObjStm/N 1/First 5/Filter 20 0 R/Length 6>>\nstream\n10 0 1\nendstream\nendobj\n");
        file.Obj(8, "8");
        file.Rows[7] = (1, file.Position, 0);
        file.Add("7 0 obj\n<</Type/ObjStm/N 1/First 5/Length 8 5 R>>\nstream\n20 0 foo\nendstream\nendobj\n");
        file.Rows[20] = (2, 7, 0);
        file.Rows[10] = (2, 3, 0);
        file.Rows[50] = file.Rows[1];

        using var reader = PdfReader.Open(file.Build(), _capOne);
        foreach (var n in new[] { 50, 10, 10, 10 })
            Ask(reader, n);

        Assert.Equal("ObjectHeaderMismatch#50; Suppressed 1", Diagnostics(reader));
    }

    [Fact]
    public void A_shared_header_answer_counts_what_its_run_suppressed()
    {
        var file = new ObjectStreamFiles();
        var at = file.Position;
        file.Add("9 0 obj\n<</Length 2 5 R>>\nstream\nabc\nendstream\nendobj\n");
        for (var i = 10; i <= 12; i++)
            file.Rows[i] = (1, at, 0);
        file.Rows[50] = file.Rows[1];

        using var reader = PdfReader.Open(file.Build(), _capOne);
        foreach (var n in new[] { 50, 10, 11, 12 })
            Ask(reader, n);

        // Each alias reports the generation of object 2 and its own header mismatch.
        Assert.Equal("ObjectHeaderMismatch#50; Suppressed 6", Diagnostics(reader));
    }

    [Fact]
    public void Entries_that_read_different_numbers_at_one_header_are_told_apart()
    {
        var file = new ObjectStreamFiles();
        var at = file.Position;
        file.Add("19 0 obj\n77\nendobj\n");
        file.Rows[5] = (1, at, 0);
        file.Rows[9] = (1, at + 1, 0); // reads "9 0 obj", and ends where the header of entry 5 ends

        using var reader = Open(file.Build());

        Ask(reader, 5);
        Assert.Equal("int 77", Ask(reader, 9));
    }

    // ── kept: the same answers with and without what is remembered ──

    private static string Everything(byte[] file, bool memos, string? password)
    {
        var limits = ReaderLimits.Defaults with { DisableResolveMemos = !memos };
        PdfDocumentReader reader;
        try
        {
            reader = PdfReader.Open(file, limits, password);
        }
        catch (Exception e) when (e is InvalidDataException or PdfPasswordException or UnsupportedPdfFeatureException)
        {
            return e.GetType().Name + e.Message;
        }

        using (reader)
        {
            var text = new StringBuilder();
            foreach (var n in reader.ObjectNumbers.Order())
                text.Append(n).Append('=').Append(Full(reader, n)).Append('\n');
            return text.Append(Diagnostics(reader)).ToString();
        }

        static string Full(PdfDocumentReader reader, int n)
        {
            try
            {
                return reader.Resolve(n) is { } value ? Deep(value) : "null";
            }
            catch (InvalidDataException e)
            {
                return e.Message;
            }
        }

        static string Deep(PdfObject value) => Serialise(value);
    }

    [Fact]
    public void Every_fixture_reads_the_same_with_and_without_the_memos()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var names = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".pdf", StringComparison.Ordinal)).ToList();
        Assert.True(names.Count >= 20, $"only {names.Count} fixtures");
        foreach (var name in names)
        {
            using var resource = assembly.GetManifestResourceStream(name)!;
            var bytes = new MemoryStream();
            resource.CopyTo(bytes);

            Assert.Equal(Everything(bytes.ToArray(), memos: false, "u"), Everything(bytes.ToArray(), memos: true, "u"));
        }
    }

    [Theory]
    [InlineData("dict(1)", "<</A 1>>", "10 0 ")]
    [InlineData("null", "<</A 1>>", "10 x ")]
    public void A_reconstructed_document_reads_as_before(string expected, string members, string head)
    {
        var file = new ObjectStreamFiles();
        file.Stream(3, $"/Type/ObjStm/N 1/First {head.Length}", Latin(head + members));
        file.Rows[10] = (2, 3, 0);

        using var reader = PdfReader.Open(file.Build(breakStartXref: true), new PdfReaderOptions { AllowReconstruction = true });

        Assert.Equal(expected, Ask(reader, 10));
        Assert.Equal(expected, Ask(reader, 10));
    }
}
