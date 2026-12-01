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

    private static byte[] Jp2Ihdr(int nc, int bpcByte, int trailing = 0)
    {
        var payload = new List<byte>();
        Jp2Append32(payload, 4u);
        Jp2Append32(payload, 4u);
        Jp2Append16(payload, (ushort)nc);
        payload.AddRange([(byte)bpcByte, 0x07, 0x00, 0x00]);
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
    /// A file whose jp2h holds exactly <paramref name="jp2h"/>, followed by <paramref name="topLevel"/>
    /// and a codestream of <paramref name="components"/> 8-bit components.
    /// </summary>
    private static byte[] Jp2Of(int components, IEnumerable<byte[]> jp2h, IEnumerable<byte[]>? topLevel = null)
    {
        var buf = new List<byte>();
        Jp2Append32(buf, 12u);
        buf.AddRange([0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A]);
        var ftyp = new List<byte>();
        ftyp.AddRange([0x6A, 0x70, 0x78, 0x20]); // brand "jpx "
        Jp2Append32(ftyp, 0u);
        ftyp.AddRange([0x6A, 0x70, 0x78, 0x20]);
        buf.AddRange(Jp2Box("ftyp", [.. ftyp]));
        buf.AddRange(Jp2Box("jp2h", [.. jp2h.SelectMany(b => b)]));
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

    private static void AssertRead(byte[] jp2, params string[] expected)
    {
        var actual = Jp2Findings(jp2).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, actual);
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

    // ── pclr (I.5.3.4) ────────────────────────────────────────────────────────────────────────────

    private static readonly byte[] _twoColumns = Jp2Cmap((0, 1, 0), (0, 1, 1));

    [Fact]
    public void Jpeg2000_RowP1_AtMostOnePclrInAHeader()
    {
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), _twoColumns), Jp2Rule1);
        AssertRead(Jp2With(1, Jp2PclrOf(2, 8, 8), Jp2PclrOf(2, 8, 8), _twoColumns));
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
    public void Jpeg2000_RowD1_AtMostOneCdefInALayerHeader()
    {
        var twoColour = Jp2Cdefs((0, 0, 1), (1, 0, 2));
        AssertRead(Jp2Top(2, Jp2Layer(twoColour)), Jp2Rule1);
        AssertRead(Jp2Top(2, Jp2Layer(twoColour, twoColour)));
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
    }

    [Fact]
    public void Jpeg2000_ALayerOfSeveralCodestreams_IsNotNumbered()
    {
        AssertRead(Jp2Top(2, Jp2Layer(Creg(0, 1))));
        AssertRead(Jp2Top(2, Jp2Layer(Creg())));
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
    public void Jpeg2000_APaletteColumnOutsideTheDepthRange_IsFinding5()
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
}
