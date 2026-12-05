// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

namespace VellumPdf.Conformance.Tests;

// The class remarks of Jpeg2000Rule say which of the seven table box types the rule takes from
// which header, and which box of a type it uses. This theory enforces that statement over the
// whole partition of (header, box type) pairs, so a sentence about "each" or "another" cannot be
// falsified by a pair no test visited. For each of the three headers and each of the seven types
// it builds four files: the box absent, one box, and two boxes in both orders.
//
// The table below mirrors the remarks' lists:
//   jp2h holds ihdr, bpcc, pclr, cmap and cdef;
//   jpch holds ihdr, bpcc, pclr and cmap (Figure M.13);
//   jplh holds cdef, opct and creg (Figure M.14, M.11.7.6, M.11.7.7).
// A type a header holds is read from its first box, except where a row counts that type there:
// B2, P1, C1 and D1 in a jp2h, O1 and G1 in a jplh, where two boxes leave the type unread. A type
// the header does not hold is not read, whatever the header carries.
public sealed partial class PdfPreflightTests
{
    private enum PartHeader { Jp2h, Jpch, Jplh }

    private enum PartType { Ihdr, Bpcc, Pclr, Cmap, Cdef, Opct, Creg }

    private static bool PartHolds(PartHeader header, PartType type) => header switch
    {
        PartHeader.Jp2h => type is PartType.Ihdr or PartType.Bpcc or PartType.Pclr or PartType.Cmap
            or PartType.Cdef,
        PartHeader.Jpch => type is PartType.Ihdr or PartType.Bpcc or PartType.Pclr or PartType.Cmap,
        _ => type is PartType.Cdef or PartType.Opct or PartType.Creg,
    };

    private static bool PartCounts(PartHeader header, PartType type) => header switch
    {
        PartHeader.Jp2h => type is PartType.Bpcc or PartType.Pclr or PartType.Cmap or PartType.Cdef,
        PartHeader.Jplh => type is PartType.Opct or PartType.Creg,
        _ => false,
    };

    // The findings of test 6.2.8.3 when the type's box is absent, when the first box it reads is
    // a (the "A" box), when that box is b, and when two boxes of a counting row leave it unread.
    // A is chosen so that reading it changes the findings: a 39-bit depth for ihdr, bpcc, pclr and
    // cmap (test 5), a layer that leaves one colour channel for cdef and opct, and the jpch
    // numbered 1 for creg. B is the neutral box that gives the absent result.
    private static (string[] Absent, string[] A, string[] B, string[] Unread) PartExpect(
        PartType type) => type switch
        {
            PartType.Ihdr or PartType.Bpcc or PartType.Pclr or PartType.Cmap
                => ([], [Jp2Rule5], [], []),
            PartType.Cdef or PartType.Opct => ([Jp2Rule1], [], [Jp2Rule1], []),
            _ => ([Jp2Rule5], [], [Jp2Rule5], []),
        };

    private static byte[][] PartBoxes(PartType type, bool a) => type switch
    {
        PartType.Ihdr => [a ? Jp2Ihdr(3, 0x26) : Jp2Ihdr(3, 7)],
        PartType.Bpcc => [a ? Jp2BpccRaw(38, 38, 38) : Jp2BpccRaw(7, 7, 7)],
        PartType.Pclr => [a ? Jp2PclrRaw(1, [7, 7, 38, 7], 8) : Jp2PclrRaw(1, [7, 7, 7, 7], 4)],
        PartType.Cmap => [a
            ? Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2))
            : Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 3))],
        PartType.Cdef => [a ? Jp2Cdefs((0, 0, 1), (1, 1, 0)) : Jp2Cdefs((0, 0, 1), (1, 0, 2))],
        PartType.Opct => [a ? Jp2Opct(0) : Jp2Opct(2, 2, 0, 0)],
        _ => [a ? Creg(1) : Creg(0)],
    };

    // A file whose header <paramref name="header"/> holds <paramref name="boxes"/> of the type
    // and whose other boxes are the fixed ones the type's observation needs.
    private static byte[] PartFile(PartHeader header, PartType type, byte[][] boxes)
    {
        var jp2h = new List<byte[]>();
        var top = new List<byte[]>();
        var components = 3;
        byte[][] inJp2h = header == PartHeader.Jp2h ? boxes : [];
        byte[][] inJpch = header == PartHeader.Jpch ? boxes : [];
        byte[][] inJplh = header == PartHeader.Jplh ? boxes : [];
        switch (type)
        {
            case PartType.Ihdr:
                jp2h.AddRange(inJp2h);
                jp2h.Add(Jp2Srgb());
                if (header != PartHeader.Jp2h)
                    jp2h.Insert(0, Jp2Ihdr(3, 7));
                break;
            case PartType.Bpcc:
                jp2h.Add(Jp2Ihdr(3, 0xFF));
                jp2h.AddRange(inJp2h);
                jp2h.Add(Jp2Srgb());
                break;
            case PartType.Pclr:
            case PartType.Cmap:
                components = 1;
                jp2h.Add(Jp2Ihdr(1, 7));
                jp2h.Add(Jp2Srgb());
                jp2h.AddRange(inJp2h);
                // The other half of the palette is fixed, in the jp2h, so the box under test is
                // the only one that varies: three of the four 8-bit columns, one of 39 bits.
                jp2h.Add(type == PartType.Pclr
                    ? Jp2Cmap((0, 1, 0), (0, 1, 1), (0, 1, 2))
                    : Jp2PclrRaw(1, [7, 7, 38, 7], 8));
                break;
            default:
                components = type == PartType.Creg ? 3 : 2;
                jp2h.Add(Jp2Ihdr(components, 7));
                jp2h.AddRange(inJp2h);
                jp2h.Add(Jp2Srgb());
                break;
        }

        switch (header, type)
        {
            case (PartHeader.Jpch, PartType.Bpcc):
                top.Add(Jp2Box("jpch", [.. Jp2Ihdr(3, 0xFF), .. inJpch.SelectMany(b => b)]));
                break;
            case (_, PartType.Creg):
                top.Add(Jp2Layer(inJplh));
                top.Add(Jp2Box("jpch", [.. Jp2Ihdr(3, 0x26), .. inJpch.SelectMany(b => b)]));
                top.Add(Jp2Box("jpch", Jp2Ihdr(3, 7)));
                break;
            case (PartHeader.Jpch, _):
                top.Add(Jp2Box("jpch", [.. inJpch.SelectMany(b => b)]));
                break;
            case (PartHeader.Jplh, _):
                top.Add(Jp2Layer(inJplh));
                break;
        }

        return Jp2Of(components, jp2h, top);
    }

    public static TheoryData<string, string, int> HeaderPartitionCases()
    {
        var data = new TheoryData<string, string, int>();
        foreach (var header in Enum.GetValues<PartHeader>())
        {
            foreach (var type in Enum.GetValues<PartType>())
            {
                for (var row = 0; row < 4; row++)
                    data.Add(header.ToString(), type.ToString(), row);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(HeaderPartitionCases))]
    public void Jpeg2000_HeaderPartition_EachTypeIsReadFromTheHeadersThatHoldItAndFirstBoxWins(
        string headerName, string typeName, int row)
    {
        var header = Enum.Parse<PartHeader>(headerName);
        var type = Enum.Parse<PartType>(typeName);
        var (absent, wideA, wideB, unread) = PartExpect(type);
        var a = PartBoxes(type, a: true);
        var b = PartBoxes(type, a: false);
        var held = PartHolds(header, type);
        var counted = PartCounts(header, type);

        byte[][] boxes;
        string[] expected;
        switch (row)
        {
            case 0:
                boxes = [];
                expected = absent;
                break;
            case 1:
                boxes = a;
                expected = held ? wideA : absent;
                break;
            case 2:
                boxes = [.. a, .. b];
                expected = !held ? absent : counted ? unread : wideA;
                break;
            default:
                boxes = [.. b, .. a];
                expected = !held ? absent : counted ? unread : wideB;
                break;
        }

        AssertRead(PartFile(header, type, boxes), expected);
    }
}
