// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Conformance.Tests;

// One test per row of the table in the class remarks of Jpeg2000Rule: a box is untrusted exactly
// when one of its rows fails, and nothing else makes it untrusted. Every test names its row and
// uses a file that reports something when the box is read (two colour channels, say), so an empty
// result shows the box was not trusted and the matching file with the row satisfied shows it was.
// ISO/IEC 15444-1 I.5.3 was read on NEN Connect and is not held; ISO/IEC 15444-2 M.11 is held.
public sealed partial class PdfPreflightTests
{
    // ── builders: whole files from the boxes the caller chooses ───────────────────────────────────

    private static byte[] Jp2Ihdr(int nc, int bpcByte, int trailing = 0, int c = 7, int unkC = 0, int ipr = 0)
    {
        var payload = new List<byte>();
        Jp2Append32(payload, 4u);
        Jp2Append32(payload, 4u);
        Jp2Append16(payload, (ushort)nc);
        payload.AddRange([(byte)bpcByte, (byte)c, (byte)unkC, (byte)ipr]);
        payload.AddRange(new byte[trailing]);
        return Jp2Box("ihdr", [.. payload]);
    }

    /// <summary>
    /// A File Type box of a brand and compatibility codes (four characters each).
    /// </summary>
    private static byte[] Jp2Ftyp(string brand, params string[] compatible)
    {
        var payload = new List<byte>();
        payload.AddRange(System.Text.Encoding.ASCII.GetBytes(brand));
        Jp2Append32(payload, 0u);
        foreach (var code in compatible)
            payload.AddRange(System.Text.Encoding.ASCII.GetBytes(code));
        return Jp2Box("ftyp", [.. payload]);
    }

    /// <summary>A colr box of METH, APPROX and the bytes after APPROX; PREC is 0.</summary>
    private static byte[] Jp2Colr(byte meth, byte approx, params byte[] methdat)
        => Jp2Box("colr", [meth, 0, approx, .. methdat]);

    private static byte[] Jp2Srgb()
    {
        var payload = new List<byte> { 0x01, 0x00, 0x00 };
        Jp2Append32(payload, 16u);
        return Jp2Box("colr", [.. payload]);
    }

    /// <summary>
    /// A bpcc box of raw bytes, each depth minus one with the sign in the top bit.
    /// </summary>
    private static byte[] Jp2BpccRaw(params int[] ssiz) => Jp2Box("bpcc", [.. ssiz.Select(s => (byte)s)]);

    /// <summary>
    /// A file whose jp2h holds <paramref name="jp2h"/>, followed by <paramref name="topLevel"/>
    /// and a codestream of <paramref name="components"/> 8-bit components. The jp2h also holds a
    /// colr box of METH 4 (<c>_meth4</c>) unless the caller passed it: only test 3 reports it, so
    /// a row that threw instead of refusing its box would end the scan before test 3 and the
    /// file would show it (see <see cref="AssertRead"/>). The file opens with
    /// <paramref name="fileType"/>, one File Type box of brand "jp2 " listing "jp2 " when the
    /// caller gives none.
    /// </summary>
    private static byte[] Jp2Of(
        int components, IEnumerable<byte[]> jp2h, IEnumerable<byte[]>? topLevel = null,
        IEnumerable<byte[]>? fileType = null)
    {
        var buf = new List<byte>();
        Jp2Append32(buf, 12u);
        buf.AddRange([0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A]);
        foreach (var box in fileType ?? [Jp2Ftyp("jp2 ", "jp2 ")])
            buf.AddRange(box);
        var children = jp2h.ToList();
        if (!children.Any(c => ReferenceEquals(c, _meth4)))
            children.Add(_meth4);
        buf.AddRange(Jp2Box("jp2h", [.. children.SelectMany(b => b)]));
        foreach (var box in topLevel ?? [])
            buf.AddRange(box);
        buf.AddRange(Jp2Box("jp2c", Jp2BuildRawCodestream(components, [.. Enumerable.Repeat(8, components)])));
        return [.. buf];
    }

    /// <summary>A jp2h of ihdr (BPC 8) and sRGB followed by <paramref name="more"/>.</summary>
    private static byte[] Jp2With(int nc, params byte[][] more)
        => Jp2Of(Math.Min(nc, 16), [Jp2Ihdr(nc, 7), Jp2Srgb(), .. more]);

    /// <summary>A jp2h of ihdr (BPC 8) and sRGB, then the given top-level boxes.</summary>
    private static byte[] Jp2Top(int nc, params byte[][] topLevel)
        => Jp2Of(Math.Min(nc, 16), [Jp2Ihdr(nc, 7), Jp2Srgb()], topLevel);

    /// <summary>
    /// A pclr box of raw field values: NE, one B byte per column, then the value bytes.
    /// </summary>
    private static byte[] Jp2PclrRaw(int entries, byte[] columns, int valueBytes)
    {
        var payload = new List<byte>();
        Jp2Append16(payload, (ushort)entries);
        payload.Add((byte)columns.Length);
        payload.AddRange(columns);
        payload.AddRange(new byte[valueBytes]);
        return Jp2Box("pclr", [.. payload]);
    }

    private static byte[] Jp2PclrOf(int entries, params int[] depths)
        => Jp2PclrRaw(entries, [.. depths.Select(d => (byte)(d - 1))], entries * depths.Sum(d => (d + 7) / 8));

    // A second colr box, of METH 4 and APPROX 1 (one byte of METHDAT, which M.11.7.2 asks for),
    // that only test 3 reports. Files that carry it show that a box left unread does not stop the
    // other tests: the rule's catch-all would otherwise hide a throw as "nothing".
    private static readonly byte[] _meth4 = Jp2Box("colr", [4, 0, 1, 0]);

    private static byte[] Jp2Cdefs(params (int Cn, int Typ, int Asoc)[] entries) => Jp2Box("cdef", Jp2Cdef(entries));

    /// <summary>
    /// Asserts the findings of a file built by <see cref="Jp2Of"/>. Test 3 must be among them:
    /// it proves the scan got past every row, so a row that threw would fail here. It is dropped
    /// before the comparison unless the caller expects it, so <paramref name="expected"/> lists
    /// the rest.
    /// </summary>
    private static void AssertRead(byte[] jp2, params string[] expected)
    {
        var actual = Jp2Findings(jp2).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Contains(Jp2Rule3, actual);
        if (!expected.Contains(Jp2Rule3))
            actual.Remove(Jp2Rule3);
        Assert.Equal(expected.OrderBy(x => x, StringComparer.Ordinal), actual);
    }

    // ── ihdr (ISO/IEC 15444-1 I.5.3.1) ────────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_RowI1_IhdrMustBeTheFirstBoxOfJp2h()
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb()]), Jp2Rule1);
        AssertRead(Jp2Of(2, [Jp2Srgb(), Jp2Ihdr(2, 7)]));
    }

    [Fact]
    public void Jpeg2000_RowI2_IhdrContentsAreFourteenBytes()
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb()]), Jp2Rule1);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7, trailing: 1), Jp2Srgb()]));
        AssertRead(Jp2Of(2, [Jp2Box("ihdr", new byte[13]), Jp2Srgb()]));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, true)]
    [InlineData(16384, true)]
    [InlineData(16385, false)]
    public void Jpeg2000_RowI3_NcIsOneTo16384(int nc, bool read)
    {
        // Two colour channels, and 16384, are findings when the box is read.
        var file = Jp2Of(2, [Jp2Ihdr(nc, 7), Jp2Srgb()]);
        if (read)
            AssertRead(file, Jp2Rule1);
        else
            AssertRead(file);
    }

    [Theory]
    [InlineData(0x07, false)]   // 8 bits
    [InlineData(0x25, false)]   // 38 bits, the largest depth
    [InlineData(0x26, true)]    // 39 bits: reserved, and still read
    [InlineData(0x7F, true)]    // 128 bits
    [InlineData(0x87, false)]   // 8 bits, signed
    public void Jpeg2000_RowI4_ABpcOutsideTableI6_IsReadAndReportedByTest5(int bpc, bool outsideRange)
    {
        // Two components: two colour channels (test 1) whenever the box is read. A depth outside 1
        // to 38 is test 5's own finding, which refusing the box would hide.
        var file = Jp2Of(2, [Jp2Ihdr(2, bpc), Jp2Srgb()]);
        AssertRead(file, outsideRange ? [Jp2Rule1, Jp2Rule5] : [Jp2Rule1]);
    }

    [Fact]
    public void Jpeg2000_RowI5_Bpc255NeedsABpccBoxWithADepthForEveryComponent()
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);

        // No bpcc, or one too short: the depths are unknown, so test 5 has nothing to compare, and
        // the two colour channels are still counted.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2Srgb()]), Jp2Rule1);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7), Jp2Srgb()]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowI5_AJpchIhdrWithBpc255TakesItsBpccFromTheJpchNotFromTheJp2h()
    {
        // jp2h: depths 8 and 4. The jpch's ihdr says 255 and the jpch holds no bpcc box: M.11.5.1
        // puts the box in the superbox of the ihdr it explains, so the jp2h's is not borrowed.
        var jp2h = new[] { Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb() };
        AssertRead(Jp2Of(2, jp2h, [Jp2Box("jpch", Jp2Ihdr(2, 0xFF))]), Jp2Rule1);
        AssertRead(
            Jp2Of(2, jp2h, [Jp2Box("jpch", [.. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(7, 3)])]),
            Jp2Rule1, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowI5_AJpchBpccWithNoJpchIhdr_IsNotReadWithTheJp2hIhdr()
    {
        // The jp2h holds an ihdr of BPC 255 and no bpcc; the jpch holds a bpcc of 8, 8 and 16
        // bits and no ihdr. M.11.5.1 puts a bpcc in the superbox of its ihdr, so the depths stay
        // unknown and test 5 has nothing to compare.
        var jpch = Jp2Box("jpch", Jp2BpccRaw(7, 7, 15));
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2Srgb()], [jpch]));

        // The jp2h has its own bpcc: it is the one read, the jpch's uniform one is not.
        AssertRead(
            Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 15), Jp2Srgb()],
                [Jp2Box("jpch", Jp2BpccRaw(7, 7, 7))]),
            Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowI6_AnIhdrThatContradictsTheCodestream_IsReadAsWritten()
    {
        // The codestream has three components and the ihdr says two: two colour channels.
        AssertRead(Jp2Of(3, [Jp2Ihdr(2, 7), Jp2Srgb()]), Jp2Rule1);
        // The codestream's components are 8 bits and the ihdr says 4: the depths are the ihdr's,
        // all the same, so nothing to report beyond the count.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 3), Jp2Srgb()]), Jp2Rule1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(200)]
    public void Jpeg2000_RowI7_TheCompressionTypeDoesNotChangeWhatIsRead(int c)
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7, c: c), Jp2Srgb()]), Jp2Rule1);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(255, 255)]
    public void Jpeg2000_RowI8_UnkCAndIprDoNotChangeWhatIsRead(int unkC, int ipr)
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7, unkC: unkC, ipr: ipr), Jp2Srgb()]), Jp2Rule1);
    }

    [Theory]
    [InlineData(0u, 0u)]
    [InlineData(4294967295u, 4294967295u)]
    public void Jpeg2000_RowI9_HeightAndWidthAreNotRead(uint height, uint width)
    {
        var payload = new List<byte>();
        Jp2Append32(payload, height);
        Jp2Append32(payload, width);
        Jp2Append16(payload, 2);
        payload.AddRange([7, 7, 0, 0]);
        AssertRead(Jp2Of(2, [Jp2Box("ihdr", [.. payload]), Jp2Srgb()]), Jp2Rule1);
    }

    // ── bpcc (I.5.3.2, M.11.5.2) ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_RowB1_ABpccBeforeTheIhdrOfAJpch_IsStillRead()
    {
        // The jp2h says 8-bit components; the jpch puts its bpcc (8 and 4 bits) before its ihdr.
        var jpch = Jp2Box("jpch", [.. Jp2BpccRaw(7, 3), .. Jp2Ihdr(2, 0xFF)]);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb()], [jpch]), Jp2Rule1, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowB2_AtMostOneBpccInAJp2h()
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);

        // Two: the depths are unknown, and the 8 and 4 bits of the first are not read.
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1);
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 7), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowB2_WithABpcOtherThan255TwoBpccBoxesChangeNothing()
    {
        // A BPC of 0x26 is 39 bits, a depth test 5 reports: it reports it with one bpcc box, two
        // or none, because the depths are the BPC field's and no bpcc box is read.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0x26), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 0x26), Jp2BpccRaw(7, 3), Jp2BpccRaw(7, 3), Jp2Srgb()]),
            Jp2Rule1, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowB2_AJpchHoldingTwoBpccBoxes_ReadsTheFirst()
    {
        var one = Jp2Box("jpch", [.. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(7, 3), .. Jp2BpccRaw(7, 7)]);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb()], [one]), Jp2Rule1, Jp2Rule5);
        var other = Jp2Box("jpch", [.. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(7, 7), .. Jp2BpccRaw(7, 3)]);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb()], [other]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowB2_AJpchHoldingTwoBpccBoxesAndNoIhdr_ReadsNeither()
    {
        // jp2h: BPC 255 and no bpcc. The jpch holds two bpcc boxes, the first of 8, 8 and 16
        // bits, and no ihdr: M.11.5.1 puts a bpcc in the superbox of its ihdr, so neither is read
        // (I5) and the depths stay unknown.
        var two = Jp2Box("jpch", [.. Jp2BpccRaw(7, 7, 15), .. Jp2BpccRaw(7, 7, 7)]);
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2Srgb()], [two]));

        // Control: with its own ihdr the jpch is read from its first bpcc, which is test 5.
        var withIhdr = Jp2Box(
            "jpch", [.. Jp2Ihdr(3, 0xFF), .. Jp2BpccRaw(7, 7, 15), .. Jp2BpccRaw(7, 7, 7)]);
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 7), Jp2Srgb()], [withIhdr]), Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowB3_ABpccNextToABpcOtherThan255_IsNotRead()
    {
        // BPC says 8 bits for both components; the bpcc says 8 and 4, which would be test 5.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowB4_BpccHoldsOneByteForEachComponent()
    {
        // Each box here sits beside a BPC of 255; with another BPC the box is not read (row B3).
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7), Jp2Srgb()]), Jp2Rule1);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(), Jp2Srgb()]), Jp2Rule1);

        // One byte too many: the first two would be 8 and 4 bits, so only the row can refuse it.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3, 3), Jp2Srgb()]), Jp2Rule1);

        // One byte too few for three components: a reader that repeated the last entry would take
        // 8, 16 and 16 bits and report test 5, so only a refusal gives nothing.
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 15), Jp2Srgb()]));
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 3), Jp2Srgb()]), Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowB4_WithABpcOtherThan255ABpccOfAnotherLengthChangesNothing()
    {
        // As for row B2: the 39 bits of BPC 0x26 are reported whatever the bpcc box holds.
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 0x26), Jp2BpccRaw(7), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 0x26), Jp2BpccRaw(7, 3, 3), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowB4_AJpchBpccOfAnotherLength_IsRefusedToo()
    {
        // The jp2h says 8 bits; the jpch's own ihdr says 255 and its bpcc holds 8, 8 and 4 bits
        // when it has NC (3) bytes, which is test 5. Two bytes or four give no depth.
        var jp2h = new[] { Jp2Ihdr(3, 7), Jp2Srgb() };
        AssertRead(
            Jp2Of(3, jp2h, [Jp2Box("jpch", [.. Jp2Ihdr(3, 0xFF), .. Jp2BpccRaw(7, 7, 3)])]),
            Jp2Rule5);
        AssertRead(Jp2Of(3, jp2h, [Jp2Box("jpch", [.. Jp2Ihdr(3, 0xFF), .. Jp2BpccRaw(7, 7)])]));
        AssertRead(
            Jp2Of(3, jp2h, [Jp2Box("jpch", [.. Jp2Ihdr(3, 0xFF), .. Jp2BpccRaw(7, 7, 3, 3)])]));
    }

    [Fact]
    public void Jpeg2000_RowB5_ABpccThatContradictsTheCodestream_IsReadAsWritten()
    {
        // The codestream's components are 8 bits; the box says 4 and 2, and the rule takes the box.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(3, 1), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(3, 3), Jp2Srgb()]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowB6_ABpccOfAJpxCodestreamWithATransformation_IsReadAsWritten()
    {
        // jpch: depths 4 and 8, as after an inverse transformation; the codestream's own are 8
        // and 8.
        var jpch = Jp2Box("jpch", [.. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(3, 7)]);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb()], [jpch]), Jp2Rule1, Jp2Rule5);
    }

    [Theory]
    [InlineData(0x26, true)]  // 39 bits: reserved, and still read
    [InlineData(0x7F, true)]  // 128 bits
    [InlineData(0xFF, true)]  // the BPC marker for varying depths has no meaning here
    [InlineData(0x25, false)] // 38 bits
    public void Jpeg2000_RowB7_ABpccEntryOutsideTableI8_IsReadAndReportedByTest5(int entry, bool outside)
    {
        // The other entry is 8 bits, so test 5 reports either way; the finding says which half.
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, entry), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);
        var uniform = Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(entry, entry), Jp2Srgb()]);
        AssertRead(uniform, outside ? [Jp2Rule1, Jp2Rule5] : [Jp2Rule1]);
    }

    // ── colr, as tests 2 to 4 read it (the table has no rows for it) ─────────────────────────────

    private static byte[] Jp2OfColr(params byte[][] colr) => Jp2Of(2, [Jp2Ihdr(2, 7), .. colr]);

    [Fact]
    public void Jpeg2000_Colr_AColrWithNoMethdat_IsNotCounted()
    {
        // _meth4 has APPROX 1. A second box with APPROX 1 breaks test 2; the same box cut to 3, 2
        // or no bytes has no METHDAT (M.11.7.2: its length may not be 0), so tests 2 to 4 do not
        // count it. A box of METH 9 and APPROX 1 is a second APPROX 1 when it has one METHDAT byte.
        AssertRead(
            Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Colr(1, 1, 0, 0, 0, 16)), Jp2Rule1, Jp2Rule2);
        AssertRead(Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Colr(9, 1, 0)), Jp2Rule1, Jp2Rule2);
        AssertRead(Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Colr(9, 1)), Jp2Rule1);
        AssertRead(Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Box("colr", [1, 0])), Jp2Rule1);
        AssertRead(Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Box("colr", [])), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_Colr_AMethOutsideTableM22_IsCountedAndJudgedByTest3()
    {
        // METH 9 with APPROX 1 and _meth4's APPROX 1: two of them, so test 2 counts the METH 9 box.
        AssertRead(Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Colr(9, 1, 0)), Jp2Rule1, Jp2Rule2);
    }

    [Fact]
    public void Jpeg2000_Colr_AnApproxOtherThanOne_IsNotCountedAsOne()
    {
        // With _meth4 these have one APPROX of 1; a value of 0 or 5 is not a second one.
        AssertRead(Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Colr(1, 5, 0, 0, 0, 16)), Jp2Rule1);
        AssertRead(
            Jp2OfColr(Jp2Colr(1, 0, 0, 0, 0, 16), Jp2Colr(1, 1, 0, 0, 0, 16)), Jp2Rule1, Jp2Rule2);
    }

    [Fact]
    public void Jpeg2000_Colr_TheEnumeratedColourSpaceIsTheFourBytesAfterApproxOfAMeth1Box()
    {
        AssertRead(Jp2OfColr(Jp2Colr(1, 2, 0, 0, 0, 19)), Jp2Rule1, Jp2Rule4);

        // Too short to hold the field: test 4 has nothing to read.
        AssertRead(Jp2OfColr(Jp2Colr(1, 2, 0, 0, 0)), Jp2Rule1);

        // Bytes after the field are not read; a METH 2 box has a profile there, never this field.
        AssertRead(Jp2OfColr(Jp2Colr(1, 2, 0, 0, 0, 19, 9, 9)), Jp2Rule1, Jp2Rule4);
        AssertRead(Jp2OfColr(Jp2Colr(2, 2, 0, 0, 0, 19)), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_Colr_AnEnumeratedColourSpaceOtherThan161718_IsReadAndOnly19IsReported()
    {
        AssertRead(Jp2OfColr(Jp2Colr(1, 2, 0, 0, 0, 20)), Jp2Rule1);
        AssertRead(Jp2OfColr(Jp2Colr(1, 2, 0, 0, 0, 17)), Jp2Rule1);

        // Every box is read, not only the first: the CIEJab box comes second.
        AssertRead(
            Jp2OfColr(Jp2Colr(1, 2, 0, 0, 0, 17), Jp2Colr(1, 3, 0, 0, 0, 19)), Jp2Rule1, Jp2Rule4);
    }

    // ── pclr (I.5.3.4) ────────────────────────────────────────────────────────────────────────────

    private static readonly byte[] _twoColumns = Jp2Cmap((0, 1, 0), (0, 1, 1));

    [Fact]
    public void Jpeg2000_RowP1_AtMostOnePclrInAHeader()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), _twoColumns), Jp2Rule1);
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2PclrOf(2, 8, 8), _twoColumns));
    }

    [Fact]
    public void Jpeg2000_RowP1_AJpchHoldingTwoPclrBoxes_ReadsTheFirst()
    {
        // jp2h has one component and no palette. The first jpch pclr has two columns,
        // the second three.
        var jpch = Jp2Box("jpch", [.. Jp2PclrOf(2, 8, 8), .. Jp2PclrOf(2, 8, 8, 8), .. _twoColumns]);
        AssertRead(Jp2Top(1, jpch), Jp2Rule1);

        // The first one is the one read: one malformed first box is not saved by a good second.
        var bad = Jp2Box("jpch", [.. Jp2PclrRaw(4, [7, 7], 7), .. Jp2PclrOf(2, 8, 8), .. _twoColumns]);
        AssertRead(Jp2Top(1, bad));
    }

    [Fact]
    public void Jpeg2000_RowP2_PclrAndCmapAreBothPresentOrBothAbsent()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), _twoColumns), Jp2Rule1);
        AssertRead(Jp2With(2, Jp2PclrOf(2, 8, 8)));
        AssertRead(Jp2With(2, Jp2Cmap((0, 0, 0), (1, 0, 0))));
        AssertRead(Jp2With(2), Jp2Rule1);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1024, true)]
    [InlineData(0, false)]
    [InlineData(1025, false)]
    public void Jpeg2000_RowP3_NeIsOneTo1024(int entries, bool read)
    {
        var file = Jp2With(1, Jp2PclrRaw(entries, [7, 7], entries * 2), _twoColumns);
        if (read)
            AssertRead(file, Jp2Rule1);
        else
            AssertRead(file);
    }

    [Fact]
    public void Jpeg2000_RowP3_PclrTooShortForNeAndNpcIsNotRead()
    {
        AssertRead(Jp2With(1, Jp2Box("pclr", [0x00, 0x01]), _twoColumns, _meth4), Jp2Rule3);
    }

    [Fact]
    public void Jpeg2000_RowP4_NpcIsOneTo255AndEveryColumnHasItsByte()
    {
        // NPC 0 with a mapping that uses no column: only the row can refuse it.
        AssertRead(
            Jp2With(2, Jp2PclrRaw(1, [], 0), Jp2Cmap((0, 0, 0), (1, 0, 0)), _meth4), Jp2Rule3);
        AssertRead(
            Jp2With(1, Jp2Box("pclr", [0x00, 0x01, 0x03, 0x07, 0x07]), _twoColumns, _meth4), Jp2Rule3); // NPC 3, two B bytes
        AssertRead(Jp2With(1, Jp2PclrOf(1, [.. Enumerable.Repeat(8, 255)]), _twoColumns), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowP5_PclrContentsHoldNpcTimesNeValuesOfTheirColumnWidth()
    {
        // Two columns, 4 entries, 8 bits each: 8 value bytes.
        AssertRead(Jp2With(1, Jp2PclrRaw(4, [7, 7], 8), _twoColumns), Jp2Rule1);
        AssertRead(Jp2With(1, Jp2PclrRaw(4, [7, 7], 7), _twoColumns));
        AssertRead(Jp2With(1, Jp2PclrRaw(4, [7, 7], 9), _twoColumns));
        AssertRead(Jp2With(1, Jp2PclrRaw(4, [7, 7], 0), _twoColumns));
    }

    [Theory]
    [InlineData(7, 8, true)]   // two 8-bit columns, 4 entries: one byte per value
    [InlineData(7, 16, false)]
    [InlineData(8, 16, true)]  // 9 bits are stored in 16-bit fields
    [InlineData(8, 8, false)]
    [InlineData(15, 16, true)]
    [InlineData(15, 8, false)]
    [InlineData(16, 24, true)] // 17 bits take three bytes
    [InlineData(16, 16, false)]
    public void Jpeg2000_RowP5_AColumnsValuesTakeItsDepthRoundedUpToWholeBytes(int b, int valueBytes, bool read)
    {
        var file = Jp2With(1, Jp2PclrRaw(4, [(byte)b, (byte)b], valueBytes), _twoColumns);
        if (read)
            AssertRead(file, Jp2Rule1);
        else
            AssertRead(file);
    }

    // ── cmap (I.5.3.5) ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_RowC1_AtMostOneCmapInAHeader()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), _twoColumns, _twoColumns));
    }

    [Fact]
    public void Jpeg2000_RowC1_AJpchHoldingTwoCmapBoxes_ReadsTheFirst()
    {
        var one = Jp2Cmap((0, 1, 0));
        var jpch = Jp2Box("jpch", [.. Jp2PclrOf(2, 8, 8), .. _twoColumns, .. one]);
        AssertRead(Jp2Top(1, jpch), Jp2Rule1);
        var oneFirst = Jp2Box("jpch", [.. Jp2PclrOf(2, 8, 8), .. one, .. _twoColumns]);
        AssertRead(Jp2Top(1, oneFirst));
    }

    [Fact]
    public void Jpeg2000_RowC2_CmapContentsAreWholeFourByteEntries()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), _twoColumns), Jp2Rule1);
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Box("cmap", [0, 0, 1, 0, 0, 0, 1, 1, 0])));
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Box("cmap", [0, 0, 1, 0, 0])));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(255)]
    public void Jpeg2000_RowC3_ReservedMappingTypesAreNotRead(int type)
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Cmap((0, 1, 0), (0, type, 0))));
    }

    [Fact]
    public void Jpeg2000_RowC4_PcolIsZeroWhenMtypIsZero()
    {
        AssertRead(Jp2With(2, Jp2PclrOf(2, 8), Jp2Cmap((0, 0, 0), (1, 0, 0))), Jp2Rule1);
        AssertRead(Jp2With(2, Jp2PclrOf(2, 8), Jp2Cmap((0, 0, 0), (1, 0, 9))));
    }

    [Fact]
    public void Jpeg2000_RowC5_CmpNamesAComponentOfTheCodestream()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Cmap((0, 1, 0), (0, 1, 1))), Jp2Rule1);
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Cmap((0, 1, 0), (1, 1, 1))));
        AssertRead(Jp2With(2, Jp2PclrOf(2, 8), Jp2Cmap((0, 0, 0), (2, 0, 0))));
    }

    [Fact]
    public void Jpeg2000_RowC6_PcolNamesAPaletteColumnWhenMtypIsOne()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Cmap((0, 1, 0), (0, 1, 1))), Jp2Rule1);
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Cmap((0, 1, 0), (0, 1, 2))));
    }

    // ── cdef (I.5.3.6) ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_RowD1_AtMostOneCdefInAHeader()
    {
        var twoColour = Jp2Cdefs((0, 0, 1), (1, 0, 2));
        AssertRead(Jp2With(2, twoColour), Jp2Rule1);
        AssertRead(Jp2With(2, twoColour, twoColour));
    }

    [Fact]
    public void Jpeg2000_RowD1_ALayerHeaderHoldingTwoCdefBoxes_ReadsTheFirst()
    {
        // M.11.7.5 gives the binary format and no count, so two boxes in a layer header are not
        // refused: the first is read and the second ignored.
        var twoColour = Jp2Cdefs((0, 0, 1), (1, 0, 2));
        var broken = Jp2Cdefs((0, 0, 1), (0, 0, 1), (1, 0, 1));
        AssertRead(Jp2Top(2, Jp2Layer(twoColour)), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(twoColour, twoColour)), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(twoColour, broken)), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(broken, twoColour)));
    }

    [Fact]
    public void Jpeg2000_RowD2_CdefHasAtLeastOneEntryAndExactlyTheBytesItsCountGives()
    {
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 1), (1, 0, 2))), Jp2Rule1);
        AssertRead(Jp2With(2, Jp2Box("cdef", Jp2CdefDeclaring(0))));
        AssertRead(
            Jp2With(2, Jp2Box("cdef", Jp2CdefDeclaring(3, (0, 0, 1), (1, 0, 2))), _meth4),
            Jp2Rule3);
        AssertRead(Jp2With(2, Jp2Box("cdef", Jp2CdefDeclaring(1, (0, 0, 1), (1, 0, 2)))));
        AssertRead(Jp2With(2, Jp2Box("cdef", [0x00])));

        // With no channel at all (an empty mapping box) no description is missing, so only N = 0
        // keeps the box from being read as a list of zero colour channels.
        AssertRead(
            Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Box("cmap", []), Jp2Box("cdef", Jp2CdefDeclaring(0))));
        AssertRead(
            Jp2With(
                1, Jp2PclrOf(2, 8, 8), Jp2Box("cmap", []), Jp2Box("cdef", Jp2CdefDeclaring(1, (0, 0, 1)))),
            Jp2Rule1);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(65535, true)]
    [InlineData(3, false)]
    [InlineData(65534, false)]
    public void Jpeg2000_RowD3_ATypeInTheReservedRangeIsNotRead(int type, bool read)
    {
        // Channels 0 and 1 are colour, channel 2 has the type: two colour channels when the
        // box is read.
        var file = Jp2With(3, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, type, 0)));
        if (read)
            AssertRead(file, Jp2Rule1);
        else
            AssertRead(file);
    }

    [Fact]
    public void Jpeg2000_RowD4_NoTwoChannelsShareATypeAndAssociation()
    {
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 1), (1, 0, 2))), Jp2Rule1);
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 1), (1, 0, 1))));
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 0), (1, 0, 0))));
    }

    [Fact]
    public void Jpeg2000_RowD4_TheUnspecifiedPairMayRepeat_AndOneChannelMayRepeatAPair()
    {
        // 65535 / 65535 on two channels: two colour channels remain.
        AssertRead(
            Jp2With(4, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 65535, 65535), (3, 65535, 65535))),
            Jp2Rule1);
        // The same channel listed twice with one pair is one channel with that pair.
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 1), (0, 0, 1), (1, 0, 2))), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowD5_AColourHasAtMostOneOpacityChannel()
    {
        // Channels 2 and 3 are opacity (one plain, one premultiplied) for colour 1; two colour
        // channels remain when the box is read.
        AssertRead(Jp2With(4, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 1), (3, 2, 1))));
        AssertRead(Jp2With(4, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 1), (3, 2, 2))), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowD5_OneOpacityChannelMayBeDescribedForSeveralColours()
    {
        // Channel 3 is described as opacity for colours 1 and 2: one channel, so allowed. Channels
        // 0 to 2 are colour with depths 8, 8 and 16, so test 5 reports.
        var file = Jp2Of(4, [Jp2Ihdr(4, 0xFF), Jp2BpccRaw(7, 7, 15, 7), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 1), (3, 1, 2))]);
        AssertRead(file, Jp2Rule5);

        // The same description of one channel twice is still one channel.
        var twice = Jp2Of(4, [Jp2Ihdr(4, 0xFF), Jp2BpccRaw(7, 7, 15, 7), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 1), (3, 1, 1))]);
        AssertRead(twice, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowD6_OpacityComesFromAnUnsignedComponent()
    {
        byte[] Build(int opacityByte) => Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, opacityByte), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0))]);
        AssertRead(Build(0x07), Jp2Rule1);
        AssertRead(Build(0x87));
    }

    [Fact]
    public void Jpeg2000_RowD6_APremultipliedOpacityChannelComesFromAnUnsignedComponentToo()
    {
        byte[] Build(int opacityByte) => Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, opacityByte), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 2, 0))]);
        AssertRead(Build(0x07), Jp2Rule1);
        AssertRead(Build(0x87));
    }

    [Fact]
    public void Jpeg2000_RowD7_EveryChannelHasADescription()
    {
        AssertRead(Jp2With(3, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0))), Jp2Rule1);
        AssertRead(Jp2With(3, Jp2Cdefs((0, 0, 1), (2, 1, 0))));
    }

    [Fact]
    public void Jpeg2000_ADescriptionOfAChannelThatDoesNotExist_DescribesNothing()
    {
        // Channel 7 is not a channel: ignored, not a reason to distrust the box (and not asked
        // by D3).
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 1), (1, 0, 2), (7, 0, 3))), Jp2Rule1);
        AssertRead(Jp2With(2, Jp2Cdefs((0, 0, 1), (1, 0, 2), (7, 5, 3))), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_AChannelWithSeveralDescriptions_IsColourWhenAnyIsType0()
    {
        // The opacity channel (3) is described twice (reviewer's file: RGB 8, 8, 16 plus opacity).
        var file = Jp2Of(4, [Jp2Ihdr(4, 0xFF), Jp2BpccRaw(7, 7, 15, 7), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 0, 3), (3, 1, 1), (3, 1, 2))]);
        AssertRead(file, Jp2Rule5);

        // Channel 0 is described as colour and as opacity: it counts once, as colour, so its depth
        // 8 is compared with channel 1's 4, and two colour channels are not 1, 3 or 4.
        var both = Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (0, 1, 0), (1, 0, 2))]);
        AssertRead(both, Jp2Rule1, Jp2Rule5);
    }

    // ── opct (ISO/IEC 15444-2 M.11.7.6) ───────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_RowO1_AtMostOneOpacityBoxInALayerHeader()
    {
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(0))), Jp2Rule1);
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(0), Jp2Opct(0))));
    }

    [Fact]
    public void Jpeg2000_RowO2_ALayerHeaderWithAnOpacityBoxHasNoCdef()
    {
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(0), Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 0, 3)))));
    }

    [Fact]
    public void Jpeg2000_RowO3_OtypIsZeroOneOrTwo()
    {
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(1))), Jp2Rule1);
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(3))));
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), _meth4], [Jp2Layer(Jp2Box("opct", []))]), Jp2Rule3);
    }

    [Fact]
    public void Jpeg2000_RowO4_OtypZeroAndOneCarryNoOtherField()
    {
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(0))), Jp2Rule1);
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(0, 3))));
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Opct(1, 3, 0))));
    }

    [Fact]
    public void Jpeg2000_RowO5_ChromaKeyNchIsTheNumberOfChannels()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Opct(2, 2, 0, 0))), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Opct(2, 3, 0, 0, 0))));
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Opct(2, 3, 0, 0)))); // NCH 3, values for two
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), _meth4], [Jp2Layer(Jp2Opct(2))]), Jp2Rule3);
    }

    [Fact]
    public void Jpeg2000_RowO6_ChromaKeyValuesTakeTheirChannelsDepthRoundedUpToBytes()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Opct(2, 2, 0, 0))), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Opct(2, 2)))); // no values
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Opct(2, 2, 0, 0, 0)))); // one byte too many

        // Two 16-bit channels take two bytes each.
        byte[] Sixteen(params int[] rest) => Jp2Of(2, [Jp2Ihdr(2, 15), Jp2Srgb()], [Jp2Layer(Jp2Opct(2, rest))]);
        AssertRead(Sixteen(2, 0, 0, 0, 0), Jp2Rule1);
        AssertRead(Sixteen(2, 0, 0));

        // Two 10-bit channels take two bytes each too: the depth is rounded up, not down.
        var tenBit = Jp2Of(2, [Jp2Ihdr(2, 9), Jp2Srgb()], [Jp2Layer(Jp2Opct(2, 2, 0, 0, 0, 0))]);
        AssertRead(tenBit, Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_AnOpacityBoxOfOtyp0OnOneChannel_LeavesNoColourChannel()
    {
        // M.11.7.6 makes the last channel opacity and every other one colour: none are left.
        AssertRead(Jp2Top(1, Jp2Layer(Jp2Opct(0))), Jp2Rule1);
    }

    // ── creg (M.11.7.7) and the codestream header (M.11.6) ────────────────────────────────────────

    private static byte[] Creg(params int[] codestreams)
    {
        var payload = new List<byte>();
        Jp2Append16(payload, 1);
        Jp2Append16(payload, 1);
        foreach (var cdn in codestreams)
        {
            Jp2Append16(payload, (ushort)cdn);
            payload.AddRange([1, 1, 0, 0]);
        }

        return Jp2Box("creg", [.. payload]);
    }

    [Fact]
    public void Jpeg2000_RowG1_AtMostOneCregInALayerHeader()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Creg(0))), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(Creg(0), Creg(0))));
    }

    [Fact]
    public void Jpeg2000_RowG1_AFailingCregAlsoStopsTheJpchBeingRead()
    {
        // The jpch ihdr says 39 bits (BPC 0x26), a depth test 5 reports. With one valid creg the
        // jpch is read and the finding appears. With two creg boxes (G1), a creg of 11 bytes (G2)
        // or a creg of two entries (naming two codestreams, or one twice), the channels are not
        // numbered and no jpch is read, so the range half of test 5 tests the jp2h depths (8 bits)
        // alone.
        var jpch = Jp2Box("jpch", Jp2Ihdr(3, 0x26));
        byte[] Build(params byte[][] layerBoxes) =>
            Jp2Of(3, [Jp2Ihdr(3, 7), Jp2Srgb()], [Jp2Layer(layerBoxes), jpch]);
        AssertRead(Build(Creg(0)), Jp2Rule5);
        AssertRead(Build(Creg(0), Creg(0)));
        AssertRead(Build(Jp2Box("creg", [.. Creg(0).Skip(8), 0])));
        AssertRead(Build(Creg(0, 1)));
        AssertRead(Build(Creg(0, 0)));
    }

    [Fact]
    public void Jpeg2000_RowG2_CregContentsAreFourBytesAndWholeSixByteEntries()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Creg(0))), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Box("creg", [0, 0]))));
        AssertRead(Jp2Top(2, Jp2Layer(Jp2Box("creg", [.. Creg(0).Skip(8), 0]))));
        // n = 0: Figure M.23 opens with CDN0, so a box of the 4 header bytes alone has no entry.
        AssertRead(Jp2Top(2, Jp2Layer(Creg())));
    }

    [Fact]
    public void Jpeg2000_ALayerOfSeveralCodestreams_IsNotNumbered()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Creg(0, 1))));
    }

    [Fact]
    public void Jpeg2000_ABoxInAHeaderThatDoesNotHoldItsType_IsNotRead()
    {
        // The rule takes opct and creg from a jplh only (M.11.7.6, M.11.7.7), cdef from a jp2h or
        // a jplh and not from a jpch (Figure M.13), and ihdr, bpcc, pclr and cmap from a jp2h or a
        // jpch and not from a jplh (Figure M.14). Read, an opacity box or a cdef that makes
        // channel 1 opacity would leave one colour channel and no finding. Neither is read, so
        // both count.
        var opacity = Jp2Opct(0);
        var channel1IsOpacity = Jp2Cdefs((0, 0, 1), (1, 1, 0));
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), opacity]), Jp2Rule1);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), opacity], [Jp2Layer()]), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Box("jpch", channel1IsOpacity)), Jp2Rule1);

        // Controls: the same boxes in the header that holds them are read.
        AssertRead(Jp2Top(2, Jp2Layer(opacity)));
        AssertRead(Jp2Top(2, Jp2Layer(channel1IsOpacity)));

        // A creg in the jp2h does not number the jpch: a creg of two entries there would stop
        // the jpch being read (it has more than one entry), and the jpch ihdr of 39 bits is still
        // reported by test 5.
        var jpch39 = Jp2Box("jpch", Jp2Ihdr(3, 0x26));
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 7), Jp2Srgb(), Creg(0, 1)], [jpch39]), Jp2Rule5);

        // An ihdr, or a palette with its component mapping, in a jplh is not read: the jp2h one
        // (8 bits, no palette) governs. Read, the 39-bit depths would be reported by test 5.
        AssertRead(Jp2Top(3, Jp2Layer(Jp2Ihdr(3, 0x26))));
        var palette = Jp2PclrRaw(1, [38, 38, 38], 15);
        var mapping = Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2));
        AssertRead(Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb()], [Jp2Layer(palette, mapping)]));

        // A bpcc in a jplh is not read: the jp2h bpcc (8 bits) governs under BPC 255, and with no
        // jp2h bpcc the layer's does not stand in for it. Control: the same 39-bit bpcc in the
        // jp2h is read.
        byte[] Bpcc255(byte[] bpcc, IEnumerable<byte[]>? topLevel = null) =>
            Jp2Of(3, [Jp2Ihdr(3, 0xFF), bpcc, Jp2Srgb()], topLevel);
        AssertRead(Bpcc255(Jp2BpccRaw(7, 7, 7), [Jp2Layer(Jp2BpccRaw(38, 38, 38))]));
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2Srgb()], [Jp2Layer(Jp2BpccRaw(38, 38, 38))]));
        AssertRead(Bpcc255(Jp2BpccRaw(38, 38, 38)), Jp2Rule5);

        // A creg in a jpch is not read: the layer has none, so the layer's codestream is
        // codestream 0 and its jpch (ihdr of 39 bits) is the one read, though its creg names
        // codestream 1, whose jpch is 8 bits.
        var named1 = Jp2Box("jpch", [.. Jp2Ihdr(3, 0x26), .. Creg(1)]);
        AssertRead(Jp2Top(3, Jp2Layer(), named1, Jp2Box("jpch", Jp2Ihdr(3, 7))), Jp2Rule5);

        // An opct in a jpch is not read: both channels count.
        AssertRead(Jp2Top(2, Jp2Box("jpch", Jp2Opct(0))), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_OfTwoIhdrBoxesInAHeader_TheRuleUsesTheFirst()
    {
        // No row counts ihdr boxes, so the first is the one used. Its 39-bit depth is reported by
        // test 5; with the 8-bit box first test 5 reports nothing.
        var wide = Jp2Ihdr(3, 0x26);
        var narrow = Jp2Ihdr(3, 7);
        AssertRead(Jp2Of(3, [wide, narrow, Jp2Srgb()]), Jp2Rule5);
        AssertRead(Jp2Of(3, [narrow, wide, Jp2Srgb()]));
        AssertRead(Jp2Top(3, Jp2Box("jpch", [.. wide, .. narrow])), Jp2Rule5);
        AssertRead(Jp2Top(3, Jp2Box("jpch", [.. narrow, .. wide])));
    }

    [Fact]
    public void Jpeg2000_ACodestreamHeaderBoxHoldingOnlyALabel_ChangesNothing()
    {
        // One codestream with a jpch box that has no ihdr, bpcc, pclr or cmap: read like any other.
        var label = Jp2Box("lbl ", [(byte)'a']);
        AssertRead(Jp2Top(2, Jp2Box("jpch", label)), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Box("jpch", [])), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_AnEmptyJpchAndACregNamingOneCodestream_AreTheBaselineCase()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Creg(0)), Jp2Box("jpch", [])), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_TheCodestreamHeadersPaletteOverridesTheJp2hDefault()
    {
        // jp2h has one component and no palette: one colour channel. The jpch palette makes two.
        var jpch = Jp2Box("jpch", [.. Jp2PclrOf(2, 8, 8), .. _twoColumns]);
        AssertRead(Jp2Top(1, jpch), Jp2Rule1);
        AssertRead(Jp2With(1));
    }

    [Fact]
    public void Jpeg2000_TheCodestreamHeadersIhdrAndBpccOverrideTheJp2hDefaults()
    {
        // jp2h says three components of 8 bits; the jpch says two with depths 8 and 4.
        var jpch = Jp2Box("jpch", [.. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(7, 3)]);
        AssertRead(Jp2Of(2, [Jp2Ihdr(3, 7), Jp2Srgb()], [jpch]), Jp2Rule1, Jp2Rule5);
        AssertRead(Jp2Of(2, [Jp2Ihdr(3, 7), Jp2Srgb()]));
    }

    [Fact]
    public void Jpeg2000_ACregNamingCodestream1_ReadsTheSecondCodestreamHeader()
    {
        var plain = Jp2Box("jpch", []);
        var palette = Jp2Box("jpch", [.. Jp2PclrOf(2, 8, 8), .. _twoColumns]);
        AssertRead(Jp2Top(1, Jp2Layer(Creg(1)), plain, palette), Jp2Rule1);
        AssertRead(Jp2Top(1, Jp2Layer(Creg(0)), plain, palette));
    }

    // ── a palette's index component has its own depth, and a column's sign is not part of it ──────

    [Fact]
    public void Jpeg2000_ThePaletteIndexComponentOutsideTheDepthRange_IsStillFinding5()
    {
        // BPC byte 39 is 40 bits. The three palette columns are 8 bits each.
        var file = Jp2Of(1, [Jp2Ihdr(1, 39), Jp2Srgb(), Jp2PclrOf(2, 8, 8, 8),
            Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2))]);
        AssertRead(file, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowP6_APaletteColumnOutsideTheDepthRange_IsReadAndReportedByTest5()
    {
        // B byte 38 is 39 bits; the index component is 8 bits. Three such columns, 5 bytes each.
        var file = Jp2With(1, Jp2PclrRaw(1, [38, 38, 38], 15), Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2)));
        AssertRead(file, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_APaletteColumnsSignBitIsNotPartOfItsDepthOrItsWidth()
    {
        // B bytes 0x07 and 0x87: two 8-bit columns, the second signed. Read as a depth, 0x87 would
        // be 136 bits (a finding of test 5) and four bytes of values would not fill two
        // entries (P5).
        var file = Jp2With(1, Jp2PclrRaw(2, [0x07, 0x87], 4), Jp2Cmap((0, 1, 0), (0, 1, 1)));
        AssertRead(file, Jp2Rule1);
    }

    // ── D3 to D6 are asked whatever the File Type box lists ───────────────────────────────────────

    [Fact]
    public void Jpeg2000_RowsD3ToD6_AreAskedWhateverTheFileTypeBoxLists()
    {
        // M.11.7.5 frees the colour and type of a channel in a JPX file no JP2 reader can read, and
        // the rule does not read the File Type box: each of these cdef boxes fails its row, so it
        // is left unread under every File Type shape (read, each would report two colour channels).
        var shapes = new byte[][][]
        {
            [Jp2Ftyp("jp2 ", "jp2 ")],
            [Jp2Ftyp("jpx ", "jpx ")],
            [Jp2Ftyp("jpx ", "jpx ", "jp2 ")],
            [Jp2Ftyp("jpx ")],
            [Jp2Box("ftyp", [1, 2, 3, 4])],
            [],
            [Jp2Ftyp("jpx ", "jpx ", "jp2 "), Jp2Ftyp("jpx ", "jpx ")],
            [Jp2Ftyp("jpx ", "jpx "), Jp2Ftyp("jpx ", "jpx ", "jp2 ")],
        };
        var reserved = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 7, 0));
        var repeated = Jp2Cdefs((0, 0, 1), (1, 0, 1));
        var twoOpacity = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 1), (3, 1, 1), (3, 1, 2));
        var signedOpacity = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0));
        foreach (var shape in shapes)
        {
            AssertRead(Jp2Of(3, [Jp2Ihdr(3, 7), Jp2Srgb(), reserved], fileType: shape));
            AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), repeated], fileType: shape));
            AssertRead(Jp2Of(4, [Jp2Ihdr(4, 7), Jp2Srgb(), twoOpacity], fileType: shape));
            var signed = new[] { Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 0x87), Jp2Srgb(), signedOpacity };
            AssertRead(Jp2Of(3, signed, fileType: shape));
        }
    }

    [Fact]
    public void Jpeg2000_RowsD3ToD6_AreNotAskedOfAJp2hCdefAnOpacityBoxReplaces()
    {
        // The layer's Opacity box (type 2, a chroma key) governs, so the jp2h cdef, whose type 5
        // fails D3, is never asked and the two colour channels are counted.
        var reserved = Jp2Cdefs((0, 0, 1), (1, 5, 0));
        var layer = Jp2Layer(Jp2Opct(2, 2, 0, 0));
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), reserved], [layer]), Jp2Rule1);

        // Control: with no layer header the same cdef is the governing one, fails D3 and is not
        // read, so the colour channels are unknown and test 1 reports nothing (D1).
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), reserved]));
    }

    [Fact]
    public void Jpeg2000_RowsD3ToD6_AreNotAskedOfAJp2hCdefALayerCdefReplaces()
    {
        // The layer's cdef governs, so the jp2h cdef, whose type 5 fails D3, is never asked and
        // the two colour channels the layer's cdef gives are counted.
        var reserved = Jp2Cdefs((0, 0, 1), (1, 5, 0));
        var layer = Jp2Layer(Jp2Cdefs((0, 0, 1), (1, 0, 2)));
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), reserved], [layer]), Jp2Rule1);

        // Control: with no layer header the jp2h cdef governs, fails D3 and is not read.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), reserved]));
    }

    // ── cdef rows that change nothing, and the two that need a closer reading ─────────────────────

    [Fact]
    public void Jpeg2000_RowD5_ANonColourAssociationIsNotColourOne_AndOneChannelWithBothTypesIsBoth()
    {
        // Association 0 (the whole image) is not a colour: two channels of opacity and
        // premultiplied opacity for it are read, and two colour channels remain.
        AssertRead(Jp2With(4, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0), (3, 2, 0))), Jp2Rule1);
        // One channel described as opacity and as premultiplied opacity for one colour has both.
        AssertRead(Jp2With(3, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 1), (2, 2, 1))));
        // The same channel described as opacity twice for one colour has one type.
        AssertRead(Jp2With(3, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 1), (2, 1, 1))), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowD6_ForAPaletteChannelTheSignOfTheColumnDecides_NotThatOfTheIndexComponent()
    {
        var cmap = Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2));
        var cdef = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0));

        // Unsigned index component, one signed column (the opacity channel's): refused.
        AssertRead(
            Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb(), Jp2PclrRaw(1, [7, 7, 0x87], 3), cmap, cdef]));
        // Unsigned columns: read, whatever the sign of the index component.
        AssertRead(
            Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb(), Jp2PclrRaw(1, [7, 7, 7], 3), cmap, cdef]),
            Jp2Rule1);
        AssertRead(
            Jp2Of(1, [Jp2Ihdr(1, 0x87), Jp2Srgb(), Jp2PclrRaw(1, [7, 7, 7], 3), cmap, cdef]),
            Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowD8_ACdefThatLacksAColourTheSpecificationRequires_IsReadAsWritten()
    {
        // sRGB requires three colours; the box marks two as colour and one as opacity. It still
        // says which channels are colour, and there are two.
        AssertRead(Jp2With(3, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0))), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowD9_ACdefListingOnlyColourChannelsInOrder_SaysWhatNoBoxSays()
    {
        byte[] Build(bool withCdef) => Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 15), Jp2Srgb(),
            .. withCdef ? new[] { Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 0, 3)) } : []]);
        AssertRead(Build(withCdef: false), Jp2Rule5);
        AssertRead(Build(withCdef: true), Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowD10_AMultipleComponentTransformIsNotLookedFor_TheBoxIsReadAsWritten()
    {
        // Channels 2, 1, 0 as R, G, B: not what a multiple component transformation requires, which
        // would need the codestream's COD marker to tell. Read as written: depths 8, 8 and 16.
        var file = Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 15), Jp2Srgb(),
            Jp2Cdefs((0, 0, 3), (1, 0, 2), (2, 0, 1))]);
        AssertRead(file, Jp2Rule5);
    }

    // ── the jpch's boxes, box by box ──────────────────────────────────────────────────────────────

    [Fact]
    public void Jpeg2000_ACodestreamHeadersIhdrNeedNotBeItsFirstBox()
    {
        // Figure M.13 opens a jpch with a label box, then ihdr (I1 is a jp2h row).
        var label = Jp2Box("lbl ", [(byte)'a']);
        var jpch = Jp2Box("jpch", [.. label, .. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(7, 3)]);
        AssertRead(Jp2Of(2, [Jp2Ihdr(3, 7), Jp2Srgb()], [jpch]), Jp2Rule1, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_ACodestreamHeadersCmapReplacesTheJp2hOneWithoutAJpchPalette()
    {
        // jp2h: a palette of two columns and a mapping of one channel. The jpch brings a mapping of
        // two channels and no palette, so the jp2h palette is kept: two colour channels.
        var jp2h = new[] { Jp2Ihdr(1, 7), Jp2Srgb(), Jp2PclrOf(2, 8, 8), Jp2Cmap((0, 1, 0)) };
        AssertRead(Jp2Of(1, jp2h, [Jp2Box("jpch", _twoColumns)]), Jp2Rule1);
        AssertRead(Jp2Of(1, jp2h));
    }

    [Fact]
    public void Jpeg2000_RowP2_ForAJpchItIsAskedOfThePairTheRuleReads()
    {
        // jp2h: a mapping and no palette would fail P2 alone, but a jpch palette completes the pair
        // the rule reads (a reading of M.5.2.1, since M.11.6 gives only structure).
        var jpch = Jp2Box("jpch", Jp2PclrOf(2, 8, 8));
        AssertRead(Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb(), _twoColumns], [jpch]), Jp2Rule1);
        AssertRead(Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb(), _twoColumns]));
    }
}
