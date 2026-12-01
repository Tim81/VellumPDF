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

    private static byte[] Jp2Srgb()
    {
        var payload = new List<byte> { 0x01, 0x00, 0x00 };
        Jp2Append32(payload, 16u);
        return Jp2Box("colr", [.. payload]);
    }

    /// <summary>A bpcc box of raw bytes, each depth minus one with the sign in the top bit.</summary>
    private static byte[] Jp2BpccRaw(params int[] ssiz) => Jp2Box("bpcc", [.. ssiz.Select(s => (byte)s)]);

    /// <summary>
    /// A file whose jp2h holds <paramref name="jp2h"/>, followed by <paramref name="topLevel"/>
    /// and a codestream of <paramref name="components"/> 8-bit components. The jp2h also holds a
    /// colr box of METH 4 (<c>_meth4</c>) unless the caller passed it: only test 3 reports it, so
    /// a row that threw instead of refusing its box would end the scan before test 3 and the
    /// file would show it (see <see cref="AssertRead"/>). The File Type box lists "jp2 " unless
    /// <paramref name="jp2Compatible"/> is false, so a JP2 reader can read the file.
    /// </summary>
    private static byte[] Jp2Of(
        int components, IEnumerable<byte[]> jp2h, IEnumerable<byte[]>? topLevel = null,
        bool jp2Compatible = true)
    {
        var buf = new List<byte>();
        Jp2Append32(buf, 12u);
        buf.AddRange([0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A]);
        var ftyp = new List<byte>();
        ftyp.AddRange([0x6A, 0x70, 0x78, 0x20]); // brand "jpx "
        Jp2Append32(ftyp, 0u);
        ftyp.AddRange([0x6A, 0x70, 0x78, 0x20]);
        if (jp2Compatible)
            ftyp.AddRange([0x6A, 0x70, 0x32, 0x20]); // compatible with "jp2 "
        buf.AddRange(Jp2Box("ftyp", [.. ftyp]));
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

    /// <summary>A pclr box of raw field values: NE, one B byte per column, then the value bytes.</summary>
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

    // A second colr box, of METH 4 and APPROX 1, which only test 3 reports. Files that carry it show that a box left unread
    // does not stop the other tests: the rule's catch-all would otherwise hide a throw as "nothing".
    private static readonly byte[] _meth4 = Jp2Box("colr", [4, 0, 1]);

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
        // Two components: two colour channels (test 1) whenever the box is read. A depth outside 1 to
        // 38 is test 5's own finding, which refusing the box would hide.
        var file = Jp2Of(2, [Jp2Ihdr(2, bpc), Jp2Srgb()]);
        AssertRead(file, outsideRange ? [Jp2Rule1, Jp2Rule5] : [Jp2Rule1]);
    }

    [Fact]
    public void Jpeg2000_RowI5_Bpc255NeedsABpccBoxWithADepthForEveryComponent()
    {
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb()]), Jp2Rule1, Jp2Rule5);

        // No bpcc, or one too short: the depths are unknown, so test 5 has nothing to compare, and the
        // two colour channels are still counted.
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2Srgb()]), Jp2Rule1);
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7), Jp2Srgb()]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowI5_AJpchIhdrWithBpc255TakesItsBpccFromTheJpchNotFromTheJp2h()
    {
        // jp2h: depths 8 and 4. The jpch's ihdr says 255 and the jpch holds no bpcc box: M.11.5.1 puts
        // the box in the superbox of the ihdr it explains, so the jp2h's is not borrowed.
        var jp2h = new[] { Jp2Ihdr(2, 0xFF), Jp2BpccRaw(7, 3), Jp2Srgb() };
        AssertRead(Jp2Of(2, jp2h, [Jp2Box("jpch", Jp2Ihdr(2, 0xFF))]), Jp2Rule1);
        AssertRead(Jp2Of(2, jp2h, [Jp2Box("jpch", [.. Jp2Ihdr(2, 0xFF), .. Jp2BpccRaw(7, 3)])]), Jp2Rule1, Jp2Rule5);
    }

    [Fact]
    public void Jpeg2000_RowI6_AnIhdrThatContradictsTheCodestream_IsReadAsWritten()
    {
        // The codestream has three components and the ihdr says two: two colour channels.
        AssertRead(Jp2Of(3, [Jp2Ihdr(2, 7), Jp2Srgb()]), Jp2Rule1);
        // The codestream's components are 8 bits and the ihdr says 4: the depths are the ihdr's, all
        // the same, so nothing to report beyond the count.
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
        // jp2h has one component and no palette. The first jpch pclr has two columns, the second three.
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
        AssertRead(Jp2With(2, Jp2PclrRaw(1, [], 0), Jp2Cmap((0, 0, 0), (1, 0, 0)), _meth4), Jp2Rule3);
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
        AssertRead(Jp2With(2, Jp2Box("cdef", Jp2CdefDeclaring(3, (0, 0, 1), (1, 0, 2))), _meth4), Jp2Rule3);
        AssertRead(Jp2With(2, Jp2Box("cdef", Jp2CdefDeclaring(1, (0, 0, 1), (1, 0, 2)))));
        AssertRead(Jp2With(2, Jp2Box("cdef", [0x00])));

        // With no channel at all (an empty mapping box) no description is missing, so only N = 0
        // keeps the box from being read as a list of zero colour channels.
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Box("cmap", []), Jp2Box("cdef", Jp2CdefDeclaring(0))));
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2Box("cmap", []), Jp2Box("cdef", Jp2CdefDeclaring(1, (0, 0, 1)))),
            Jp2Rule1);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(65535, true)]
    [InlineData(3, false)]
    [InlineData(65534, false)]
    public void Jpeg2000_RowD3_ATypeInTheReservedRangeIsNotRead(int type, bool read)
    {
        // Channels 0 and 1 are colour, channel 2 has the type: two colour channels when the box is read.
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
        AssertRead(Jp2With(4, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 65535, 65535), (3, 65535, 65535))), Jp2Rule1);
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
    public void Jpeg2000_RowD6_ASignedPremultipliedOpacityChannelIsNotRefusedByTheRow()
    {
        var file = Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 0x87), Jp2Srgb(),
            Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 2, 0))]);
        AssertRead(file, Jp2Rule1);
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
        // Channel 7 is not a channel: ignored, not a reason to distrust the box (and not read by D3).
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
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), _meth4], [Jp2Layer(Jp2Box("opct", []))]), Jp2Rule3);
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
        // B bytes 0x07 and 0x87: two 8-bit columns, the second signed. Read as a depth, 0x87 would be
        // 136 bits (a finding of test 5) and four bytes of values would not fill two entries (P5).
        var file = Jp2With(1, Jp2PclrRaw(2, [0x07, 0x87], 4), Jp2Cmap((0, 1, 0), (0, 1, 1)));
        AssertRead(file, Jp2Rule1);
    }

    // ── D3 to D6 are not asked of a JPX file no JP2 reader can read (M.11.7.5) ────────────────────

    private static byte[] WithoutFileTypeBox(byte[] file)
    {
        // The signature box is 12 bytes; the File Type box follows it.
        var length = (int)((uint)(file[12] << 24 | file[13] << 16 | file[14] << 8 | file[15]));
        return [.. file.Take(12), .. file.Skip(12 + length)];
    }

    [Fact]
    public void Jpeg2000_RowsD3ToD6_AreNotAskedOfAJpxFileNoJp2ReaderCanRead()
    {
        var reserved = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 7, 0));
        var repeated = Jp2Cdefs((0, 0, 1), (1, 0, 1));
        var twoOpacity = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 1), (3, 1, 1), (3, 1, 2));
        foreach (var (components, cdef) in new[] { (3, reserved), (2, repeated), (4, twoOpacity) })
        {
            // A JP2 reader can read the file: the box is refused and nothing is reported.
            AssertRead(Jp2Of(components, [Jp2Ihdr(components, 7), Jp2Srgb(), cdef]));
            // Nobody who reads JP2 can read it: any channel may have any colour or type.
            AssertRead(Jp2Of(components, [Jp2Ihdr(components, 7), Jp2Srgb(), cdef], jp2Compatible: false),
                Jp2Rule1);
        }

        // A signed opacity channel (D6).
        var signed = Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0));
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 0x87), Jp2Srgb(), signed]));
        AssertRead(
            Jp2Of(3, [Jp2Ihdr(3, 0xFF), Jp2BpccRaw(7, 7, 0x87), Jp2Srgb(), signed], jp2Compatible: false),
            Jp2Rule1);

        // A file with no File Type box is asked.
        AssertRead(WithoutFileTypeBox(Jp2Of(3, [Jp2Ihdr(3, 7), Jp2Srgb(), reserved], jp2Compatible: false)));
    }

    [Fact]
    public void Jpeg2000_RowsD1D2D7_AreAskedOfAJpxFileNoJp2ReaderCanRead()
    {
        // M.11.7.5 frees the colour and the type of a channel, not its description or the box's bytes.
        const bool noJp2 = false;
        var twoColour = Jp2Cdefs((0, 0, 1), (1, 0, 2));
        // Channel 2 has no description (D7): were the box read, two colour channels would be reported.
        AssertRead(Jp2Of(3, [Jp2Ihdr(3, 7), Jp2Srgb(), twoColour], jp2Compatible: noJp2));
        AssertRead(
            Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), Jp2Box("cdef", Jp2CdefDeclaring(3, (0, 0, 1), (1, 0, 2)))],
                jp2Compatible: noJp2));
        AssertRead(Jp2Of(2, [Jp2Ihdr(2, 7), Jp2Srgb(), twoColour, twoColour], jp2Compatible: noJp2));
    }

    // ── cdef rows that change nothing, and the two that need a closer reading ─────────────────────

    [Fact]
    public void Jpeg2000_RowD5_ANonColourAssociationIsNotColourOne_AndOneChannelWithBothTypesIsBoth()
    {
        // Association 0 (the whole image) is not a colour: two channels of opacity and premultiplied
        // opacity for it are read, and two colour channels remain.
        AssertRead(Jp2With(4, Jp2Cdefs((0, 0, 1), (1, 0, 2), (2, 1, 0), (3, 2, 0))), Jp2Rule1);
        // One channel described as opacity and as premultiplied opacity for the same colour has both.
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
        AssertRead(Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb(), Jp2PclrRaw(1, [7, 7, 0x87], 3), cmap, cdef]));
        // Unsigned columns: read, whatever the sign of the index component.
        AssertRead(Jp2Of(1, [Jp2Ihdr(1, 7), Jp2Srgb(), Jp2PclrRaw(1, [7, 7, 7], 3), cmap, cdef]), Jp2Rule1);
        AssertRead(Jp2Of(1, [Jp2Ihdr(1, 0x87), Jp2Srgb(), Jp2PclrRaw(1, [7, 7, 7], 3), cmap, cdef]), Jp2Rule1);
    }

    [Fact]
    public void Jpeg2000_RowD8_ACdefThatLacksAColourTheSpecificationRequires_IsReadAsWritten()
    {
        // sRGB requires three colours; the box marks two as colour and one as opacity. It still says
        // which channels are colour, and there are two.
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
