// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Core;
using VellumPdf.TestSupport;
using static VellumPdf.Reader.Tests.ObjectStreamFiles;

namespace VellumPdf.Reader.Tests;

/// <summary>
/// Object-stream members with nothing between them (#846; ISO 32000-2, 7.5.7, NOTE 7). A member ends
/// where the next one's offset says it does.
/// </summary>
public sealed class AdjacentMemberTests
{
    private static readonly string _deep = new string('[', 257) + new string(']', 257);
    private static readonly string _deepInDictionary = "<</K " + _deep + ">>";
    private static readonly string _bigReal = new string('9', 400) + ".0";

    // Members as they are written, one after another. The expected values are those of each member on
    // its own, except where "today" says that the member stays what reading on from its offset gives.
    private const string Today = "today";

    public static TheoryData<string, int[], string[]> ReadAtTheNextOffset => new()
    {
        { "123.5/N<</Good true>>", [0, 1, 2, 3, 5, 7], ["1", "2", "3", "0.5", "/N", "<</Good true >>"] },
        { "nulltruefalse1", [0, 4, 8, 13], ["null", "true", "false", "1"] },
        { "true1true.5", [0, 4, 5, 9], ["true", "1", "true", "0.5"] },
        { "/A1/Anull", [0, 2, 3, 5], ["/A", "1", "/A", "null"] },
        { "/A+2.5-.5", [0, 2, 4, 6], ["/A", "2", "0.5", "-0.5"] },
        { "1.51.", [0, 1, 3], ["1", "0.5", "1"] },
        { "12\0\0", [0, 1], ["1", "2"] },
        { "1111", [0, 1, 2, 3], ["1", "1", "1", "1"] },
        // "1 0 R" is one object where it is a value in a dictionary.
        { "12<</A 1 0 R>>3", [0, 1, 2, 14], ["1", "2", "<</A 1 0 R >>", "3"] },
        { "12345", [0, 2], ["12", "345"] },
        { "/F1", [0, 2], ["/F", "1"] },
        { "1%c\n23 %d (\ntrue%e\nnull5", [0, 4, 5, 12, 19, 23], ["1", "2", "3", "true", "null", "5"] },
        { "123 % tail", [0, 1, 2], ["1", "2", "3"] },
        // One member over a limit of the Reader's own stays refused and does not stop the others.
        { _deep + "12true/Anull", [0, 514, 515, 516, 520, 522], [Today, "1", "2", "true", "/A", "null"] },
        { _deepInDictionary + "12", [0, 521, 522], [Today, "1", "2"] },
        { "12 99999999999999999999/Atruenull", [0, 1, 2, 23, 25, 29], ["1", "2", Today, "/A", "true", "null"] },
        { "12" + _bigReal + "/Atruenull", [0, 1, 2, 404, 406, 410], ["1", "2", Today, "/A", "true", "null"] },
        { "12/(a)truenull", [0, 1, 2, 3, 6, 10], ["1", "2", Today, "string", "true", "null"] },
        // The member that is an empty name reads on into the next one, as before.
        { "12/null", [0, 1, 2, 3], ["1", "2", Today, "null"] },
    };

    [Theory]
    [MemberData(nameof(ReadAtTheNextOffset))]
    public void A_member_that_runs_past_the_next_offset_is_read_from_its_own_bytes(
        string members, int[] offsets, string[] expected)
    {
        using var reader = Open(Container(members, offsets));

        for (var i = 0; i < offsets.Length; i++)
        {
            var wanted = expected[i] == Today ? ReadOn(members, offsets[i]) : expected[i];
            Assert.Equal(wanted, Read(reader, 10 + i));
        }
    }

    [Theory]
    // Spaced controls, and members that end where the next begins whatever follows.
    [InlineData("1 2 3", new[] { 0, 2, 4 })]
    [InlineData("1true/A/B(a)<41><<>>[2]", new[] { 0, 1, 5, 7, 9, 12, 16, 20 })]
    // Offsets that are not strictly increasing, or not all inside the body.
    [InlineData("12", new[] { 0, 0, 1 })]
    [InlineData("12", new[] { 1, 0 })]
    [InlineData("12", new[] { 0, 1, 50 })]
    // Some member's bytes do not hold exactly one object: the offsets are wrong.
    [InlineData("12345 7", new[] { 0, 2 })]
    [InlineData("600 <</A 1>>", new[] { 0, 2 })]
    [InlineData("/Type/X", new[] { 0, 3 })]
    [InlineData("/FlateDecode 7", new[] { 0, 4 })]
    [InlineData("12.5 7", new[] { 0, 3 })]
    [InlineData("10 0 R", new[] { 0, 3 })]
    [InlineData("<</A 1>>2", new[] { 0, 3 })]
    [InlineData("nullx", new[] { 0, 4 })]
    [InlineData("1}", new[] { 0, 1 })]
    [InlineData("1(", new[] { 0, 1 })]
    [InlineData("true1 (", new[] { 0, 4 })]
    [InlineData("12zz", new[] { 0, 1, 2 })]
    [InlineData("12<</A>>", new[] { 0, 1, 2 })]
    [InlineData("1 x2", new[] { 0, 3 })]
    // A member that is a bare reference, which 7.5.7 forbids: it is read as before.
    [InlineData("10 0 R55", new[] { 0, 6 })]
    // A later member that is no object, though each of its tokens lexes: a bad hex string, a "]"
    // that would close a dictionary, a sign with no digit.
    [InlineData("12<4G>", new[] { 0, 1, 2 })]
    [InlineData("12<</A]", new[] { 0, 1, 2 })]
    [InlineData("12 +", new[] { 0, 1, 3 })]
    [InlineData("99999999999999999999.5", new[] { 0, 20 })]
    public void Every_other_container_reads_on_from_the_offset_as_before(string members, int[] offsets)
    {
        using var reader = Open(Container(members, offsets));

        for (var i = 0; i < offsets.Length; i++)
        {
            var wanted = offsets[i] < members.Length
                ? ReadOn(members, offsets[i])
                : Refused($"Object {10 + i} offset in object stream 3 is out of range "
                    + $"(first={HeaderLength(offsets)}, relative={offsets[i]}, body length={HeaderLength(offsets) + members.Length}).");
            Assert.Equal(wanted, Read(reader, 10 + i));
        }
    }

    [Fact]
    public void Header_pairs_in_another_order_than_the_object_numbers_are_read_by_their_offsets()
    {
        var file = Container("123", [0, 0, 0], header: "12 0 10 1 11 2 ");
        using var reader = Open(file);

        Assert.Equal(["2", "3", "1"], [Read(reader, 10), Read(reader, 11), Read(reader, 12)]);
    }

    // ── when the container is checked, and what is kept ──

    [Fact]
    public void A_container_whose_members_are_separated_is_not_checked()
    {
        var offsets = Enumerable.Range(0, 100).Select(i => 2 * i).ToArray();
        using var reader = Open(Container(string.Concat(Enumerable.Repeat("1 ", 100)), offsets));

        for (var i = 0; i < 100; i++)
            Assert.Equal("1", Read(reader, 10 + i));

        Assert.Equal(0, reader.Work.ContainerChecks);
        Assert.Equal(100, reader.Work.MemberParses);
    }

    [Theory]
    [InlineData("true")] // reading on fails
    [InlineData("1")]    // reading on runs past the next offset
    public void A_container_is_checked_once_and_its_members_then_read_from_their_own_bytes(string member)
    {
        var offsets = Enumerable.Range(0, 100).Select(i => member.Length * i).ToArray();
        using var reader = Open(Container(string.Concat(Enumerable.Repeat(member, 100)), offsets));

        for (var i = 0; i < 100; i++)
            Assert.Equal(member, Read(reader, 10 + i));

        Assert.Equal(1, reader.Work.ContainerChecks);
        // The first member is read on, and then from its own bytes; every other one once.
        Assert.Equal(101, reader.Work.MemberParses);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("1")]
    public void The_check_costs_in_proportion_to_the_number_of_members(string member)
    {
        double PerMember(int count)
        {
            var offsets = Enumerable.Range(0, count).Select(i => member.Length * i).ToArray();
            var file = Container(string.Concat(Enumerable.Repeat(member, count)), offsets);
            var best = long.MaxValue;
            for (var run = 0; run < 4; run++)
            {
                using var reader = Open(file);
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < count; i++)
                    reader.Resolve(10 + i);
                if (run > 0)
                    best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            return (double)best / count;
        }

        var few = PerMember(100);
        var many = PerMember(10_000);

        TestContext.Current.TestOutputHelper?.WriteLine($"{member}: {few:F0} B per member at 100, {many:F0} at 10,000");
        Assert.True(many <= 1.5 * few, $"{member}: {many:F0} B per member at 10,000 against {few:F0} at 100");
    }

    [Fact]
    public void A_container_that_fails_the_check_is_not_checked_again()
    {
        using var reader = Open(Container("12zz", [0, 1, 2]));

        for (var round = 0; round < 2; round++)
        {
            Assert.Equal("12", Read(reader, 10));
            Assert.StartsWith("refused", Read(reader, 12));
        }

        Assert.Equal(1, reader.Work.ContainerChecks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_second_container_number_for_the_same_stream_gives_the_same_values(bool memosOff)
    {
        var file = new ObjectStreamFiles();
        var at = file.Position;
        file.Stream(3, "/Type/ObjStm/N 4/First 20", Latin("10 0 11 1 12 2 13 3 1234"));
        file.Rows[4] = (1, at, 0);
        for (var i = 0; i < 4; i++)
            file.Rows[10 + i] = (2, 3, i);
        file.Rows[11] = (2, 4, 1);
        file.Rows[13] = (2, 4, 3);
        using var reader = PdfReader.Open(file.Build(), ReaderLimits.Defaults with { DisableResolveMemos = memosOff }, password: null);

        Assert.Equal(["1", "2", "3", "4"], [Read(reader, 10), Read(reader, 11), Read(reader, 12), Read(reader, 13)]);
        Assert.Equal(memosOff ? 2 : 1, reader.Work.ContainerChecks);
    }

    [Fact]
    public void A_cut_value_is_the_one_that_is_kept()
    {
        using var reader = Open(Container("1234", [0, 1, 2, 3]));

        Assert.Equal("1", Read(reader, 10));
        var parses = reader.Work.MemberParses;

        Assert.Equal("1", Read(reader, 10));
        Assert.Equal(parses, reader.Work.MemberParses);
    }

    [Fact]
    public void A_member_over_a_limit_answers_the_same_before_and_after_the_check()
    {
        var file = Container(_deep + "12", [0, 514, 515]);
        using var first = Open(file);
        var before = Read(first, 10);
        Assert.Equal("1", Read(first, 11));
        using var second = Open(file);
        Assert.Equal("1", Read(second, 11));

        Assert.Equal(before, Read(second, 10));
        Assert.Equal(before, Read(first, 10));
        Assert.Equal(ReadOn(_deep + "12", 0), before);
    }

    // ── once something in the document has failed to parse ──

    [Theory]
    [MemberData(nameof(ReadAtTheNextOffset))]
    public void A_cut_member_is_the_same_once_a_parse_has_failed(string members, int[] offsets, string[] expected)
    {
        using var reader = Open(WithDamagedObject(members, offsets));
        Assert.StartsWith("refused", Read(reader, 200));

        for (var i = 0; i < offsets.Length; i++)
        {
            var wanted = expected[i] == Today ? ReadOn(members, offsets[i]) : expected[i];
            Assert.Equal(wanted, Read(reader, 10 + i));
        }
    }

    // ── any offsets at all ──

    private static readonly string[] _values =
        ["1", "22", "2.5", ".5", "+3", "-4", "null", "true", "/A", "(s)", "<41>", "<<>>", "[1]", "<</K 2>>", "/", "zz"];
    private static readonly string[] _separators = ["", "", "", " ", "\n", "%c\n"];

    [Fact]
    public void Seeded_containers_keep_what_reads_today_and_read_alike_in_any_order()
    {
        var random = new Random(846);
        for (var seed = 0; seed < 3_000; seed++)
        {
            var count = random.Next(2, 7);
            var members = new StringBuilder();
            var written = new string[count];
            var offsets = new int[count];
            for (var i = 0; i < count; i++)
            {
                offsets[i] = members.Length;
                written[i] = _values[random.Next(_values.Length)];
                members.Append(written[i]).Append(_separators[random.Next(_separators.Length)]);
            }

            var body = members.ToString();
            var moved = seed % 3 == 0;
            if (moved)
                offsets[random.Next(count)] = random.Next(body.Length);

            var file = WithDamagedObject(body, offsets);
            using var forward = Open(file);
            var answers = Enumerable.Range(0, count).Select(i => Read(forward, 10 + i)).ToArray();

            using var backward = Open(file);
            using var armed = Open(file);
            Read(armed, 200);
            using var unremembered = PdfReader.Open(
                file, ReaderLimits.Defaults with { DisableResolveMemos = true }, password: null);
            for (var i = count - 1; i >= 0; i--)
            {
                var what = $"seed {seed}: {body} at {string.Join(',', offsets)}, member {i}";
                Assert.True(answers[i] == Read(backward, 10 + i), what + " (order)");
                Assert.True(answers[i] == Read(armed, 10 + i), what + " (after a failure)");
                Assert.True(answers[i] == Read(unremembered, 10 + i), what + " (memos off)");

                var next = offsets.Where(o => o > offsets[i]).DefaultIfEmpty(body.Length).Min();
                var (readOn, end) = ReadOnAndEnd(body, offsets[i]);
                if (end >= 0 && offsets[i] + end <= next)
                    Assert.True(readOn == answers[i], $"{what}: read {readOn} today, now {answers[i]}");
                if (end >= 0)
                    Assert.False(answers[i].StartsWith("refused", StringComparison.Ordinal), what + " (now refused)");

                // Every member written where the header says, and each a value the Reader takes.
                if (!moved && written.All(w => w is not ("/" or "zz")))
                    Assert.True(ReadOn(written[i], 0) == answers[i], $"{what}: {answers[i]}");
            }
        }
    }

    [Fact]
    public void A_bare_reference_answers_the_same_before_and_after_the_check()
    {
        // 7.5.7 forbids the first member. The second runs on into the third and has the check made.
        var file = Container("1 0 R5577", [0, 5, 7]);
        using (var early = Open(file))
        {
            Assert.Equal("1", Read(early, 10));
            Assert.Equal(0, early.Work.ContainerChecks);
        }

        using var late = Open(file);
        Assert.Equal("55", Read(late, 11));
        Assert.Equal(1, late.Work.ContainerChecks);
        Assert.Equal("1", Read(late, 10));
        Assert.Equal("77", Read(late, 12));
    }

    // ── other routes to a member ──

    [Fact]
    public void Adjacent_members_of_an_encrypted_container_are_read_alike()
    {
        var (encrypt, id, _) = EncryptionOf("enc-rc4-128.pdf");
        var body = HandBuiltEncryptedDocuments.Encrypt("enc-rc4-128.pdf", "u", 9, 0, Latin("10 0 11 1 12 2 123"));
        var file = new ObjectStreamFiles(pages: false);
        file.Obj(1, "<</Type/Catalog>>");
        file.Encrypt(encrypt, id);
        file.Rows[9] = (1, file.Position, 0);
        file.RawStream("9 0 obj", $"/Type/ObjStm/N 3/First 15/Length {body.Length}", body);
        for (var i = 0; i < 3; i++)
            file.Rows[10 + i] = (2, 9, i);
        using var reader = Open(file.Build(), "u");

        Assert.Equal(["1", "2", "3"], [Read(reader, 10), Read(reader, 11), Read(reader, 12)]);
    }

    [Fact]
    public void Adjacent_members_of_a_reconstructed_document_are_read_alike()
    {
        var file = new ObjectStreamFiles();
        file.Stream(3, "/Type/ObjStm/N 3/First 15", Latin("10 0 11 1 12 2 123"));
        for (var i = 0; i < 3; i++)
            file.Rows[10 + i] = (2, 3, i);
        using var reader = PdfReader.Open(
            file.Build(breakStartXref: true), new PdfReaderOptions { AllowReconstruction = true });

        Assert.Equal(["1", "2", "3"], [Read(reader, 10), Read(reader, 11), Read(reader, 12)]);
    }

    [Fact]
    public void Qpdf_reads_the_adjacent_members_as_the_Reader_does()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vellum-adjacent-{Guid.NewGuid():N}.pdf");
        var file = Container("123.5/N<</Good true>>", [0, 1, 2, 3, 5, 7]);
        File.WriteAllBytes(path, file);
        try
        {
            using var reader = Open(file);
            string[] expected = ["1", "2", "3", ".5", "/N", "<< /Good true >>"];
            string[] read = ["1", "2", "3", "0.5", "/N", "<</Good true >>"];
            for (var i = 0; i < expected.Length; i++)
            {
                ExternalTool.TryRun("qpdf", [$"--show-object={10 + i}", path], out var exit, out var shown, out var error, out var timedOut);
                Assert.False(timedOut, "qpdf timed out.");
                Assert.True(exit == 0, error);
                Assert.Equal(expected[i], shown.Trim());
                Assert.Equal(read[i], Read(reader, 10 + i));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ── helpers ──

    private static PdfDocumentReader Open(byte[] file, string? password = null) =>
        PdfReader.Open(file, new PdfReaderOptions { Password = password });

    private static int HeaderLength(int[] offsets) => offsets.Select((o, i) => $"{10 + i} {o} ".Length).Sum();

    // The container of ObjectStreamFiles.Container, with object 200 that does not parse beside it.
    private static byte[] WithDamagedObject(string members, int[] offsets)
    {
        var file = new ObjectStreamFiles();
        var head = string.Concat(offsets.Select((o, i) => $"{10 + i} {o} "));
        file.Stream(3, $"/Type/ObjStm/N {offsets.Length}/First {head.Length}", Latin(head + members));
        for (var i = 0; i < offsets.Length; i++)
            file.Rows[10 + i] = (2, 3, i);
        file.Obj(200, "[ >>");
        return file.Build();
    }

    private static string Refused(string message) => "refused: " + message;

    private static string Read(PdfDocumentReader reader, int number)
    {
        try
        {
            return Text(reader.Resolve(number));
        }
        catch (InvalidDataException e)
        {
            return Refused(e.Message);
        }
    }

    // What reading from the offset to the end of the body gives, which is what the Reader did for
    // every member before, and where that reading ends (-1 where it fails).
    private static (string Value, int End) ReadOnAndEnd(string members, int offset)
    {
        var parser = new PdfObjectParser(Latin(members).AsMemory(offset)) { NormalizeEndOfLine = true };
        try
        {
            return (Text(parser.ParseObject()), parser.Position);
        }
        catch (InvalidDataException e)
        {
            return (Refused(e.Message), -1);
        }
    }

    private static string ReadOn(string members, int offset) => ReadOnAndEnd(members, offset).Value;

    private static string Text(PdfObject? value) => value switch
    {
        null => "no object",
        PdfBoolean b => b.Value ? "true" : "false",
        PdfIndirectReference r => $"{r.ObjectNumber} {r.Generation} R",
        PdfLiteralString or PdfHexString => "string",
        PdfDictionary d => "<<" + string.Concat(d.Entries.Select(kv => $"/{kv.Key.Value} {Text(kv.Value)} ")) + ">>",
        PdfArray a => "[" + string.Join(" ", Enumerable.Range(0, a.Count).Select(i => Text(a[i]))) + "]",
        _ => value.GetType() == typeof(PdfNull) ? "null" : Serialise(value),
    };
}
