// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Images;
using static VellumPdf.Kernel.Tests.ConformanceAuditG4Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// The rule that the <c>JpxImageLoader</c> class summary states for the <c>ColorSpace</c> of a JP2
/// file, written as a model and checked against the loader over a pairwise cover of the dimensions
/// the loader reads: the colour specification, the channel count, the <c>bpcc</c> entry count, a
/// 39-bit last entry, the <c>cdef</c> box and the box that remaps the channels. A reviewer who
/// finds a new input class adds a value to an axis here.
/// </summary>
public sealed partial class ConformanceAuditG4Tests
{
    // A colour-specification kind: the colr boxes of the file in file order, and an ICC profile
    // after them. An enumerated box is METH 1, a vendor box METH 4; the ICC profile is METH 2 with
    // the colour space of its header (a length under 20 bytes cuts the header short).
    private sealed record RuleKind(
        string Id, (int Method, int Value)[] Boxes, string? Icc = null, int IccLength = 128)
    {
        public int[] Enumerated => [.. Boxes.Where(b => b.Method == 1).Select(b => b.Value)];

        public int BoxCount => Boxes.Length + (Icc is null ? 0 : 1);

        // The class summary's list of the colour specifications an image may use: an ICC profile,
        // CMYK (12) and the enumerated spaces 14, 16, 17, 18, 20, 21 and 24.
        public bool HasAllowedBox => Icc is not null
            || Enumerated.Any(e => e is 12 or 14 or 16 or 17 or 18 or 20 or 21 or 24);

        // ICC.1, Table 19, by the header's colour space: the three-component spaces, the nCLR spaces
        // (2CLR to 9CLR, ACLR to FCLR) by their digit, and GRAY; none when the header is cut short or
        // the space is not listed.
        public int? IccComponents => Icc is null || IccLength < 20 ? null : Icc switch
        {
            "GRAY" => 1,
            "XYZ " or "Lab " or "Luv " or "YCbr" or "Yxy " or "RGB " or "HSV " or "HLS " or "CMY "
                or "3CLR" => 3,
            "CMYK" or "4CLR" => 4,
            [var digit, 'C', 'L', 'R'] when digit is >= '2' and <= '9' => digit - '0',
            [var letter, 'C', 'L', 'R'] when letter is >= 'A' and <= 'F' => letter - 'A' + 10,
            _ => null,
        };
    }

    private static readonly RuleKind[] RuleKinds =
    [
        new("e16", [(1, 16)]),
        new("e17", [(1, 17)]),
        new("e12", [(1, 12)]),
        new("e12-e16", [(1, 12), (1, 16)]),
        new("e18", [(1, 18)]),
        new("e14", [(1, 14)]),
        new("icc-rgb", [], "RGB "),
        new("icc-gray", [], "GRAY"),
        new("icc-cmyk", [], "CMYK"),
        new("icc-xxxx", [], "XXXX"),
        new("icc-short", [], "RGB ", 10),
        new("icc-cmyk-e16", [(1, 16)], "CMYK"),
        new("vendor", [(4, 0)]),
        new("vendor-icc-rgb", [(4, 0)], "RGB "),
        new("e1", [(1, 1)]),
        new("e19", [(1, 19)]),
        new("e18-e20", [(1, 18), (1, 20)]),
        new("no-colr", []),
    ];

    private static readonly int[] RuleChannels = [1, 3, 4];
    private static readonly string[] RuleBpcc = ["absent", "m1", "eq", "p1"];
    private static readonly string[] RuleDepth = ["8", "39"];
    private static readonly string[] RuleCdef = ["none", "opacity", "missing", "repeated"];
    private static readonly string[] RuleRemap = ["none", "pclr", "cmap-jpx", "cmap-jp2"];

    // A pairwise cover of the six axes: every value of every axis appears with every value of
    // every other axis in at least one row. The rows are chosen greedily from the full product, in
    // a fixed order, so the cases are the same on every run. The full product is
    // 18 x 3 x 4 x 2 x 4 x 4 = 6,912 combinations.
    public static TheoryData<string, int, string, string, string, string> RuleCases()
    {
        int[] sizes =
        [
            RuleKinds.Length, RuleChannels.Length, RuleBpcc.Length, RuleDepth.Length,
            RuleCdef.Length, RuleRemap.Length,
        ];
        var uncovered = new HashSet<(int, int, int, int)>();
        for (var a = 0; a < sizes.Length; a++)
            for (var b = a + 1; b < sizes.Length; b++)
                for (var i = 0; i < sizes[a]; i++)
                    for (var j = 0; j < sizes[b]; j++)
                        uncovered.Add((a * 16 + b, i, j, 0));
        var combos = new List<int[]>();
        void Walk(int axis, int[] current)
        {
            if (axis == sizes.Length)
            {
                combos.Add([.. current]);
                return;
            }
            for (var v = 0; v < sizes[axis]; v++)
            {
                current[axis] = v;
                Walk(axis + 1, current);
            }
        }
        Walk(0, new int[sizes.Length]);

        var data = new TheoryData<string, int, string, string, string, string>();
        while (uncovered.Count > 0)
        {
            int[]? best = null;
            var bestGain = 0;
            foreach (var combo in combos)
            {
                var gain = 0;
                for (var a = 0; a < sizes.Length; a++)
                    for (var b = a + 1; b < sizes.Length; b++)
                        if (uncovered.Contains((a * 16 + b, combo[a], combo[b], 0)))
                            gain++;
                if (gain > bestGain)
                {
                    best = combo;
                    bestGain = gain;
                }
            }
            for (var a = 0; a < sizes.Length; a++)
                for (var b = a + 1; b < sizes.Length; b++)
                    uncovered.Remove((a * 16 + b, best![a], best[b], 0));
            data.Add(RuleKinds[best![0]].Id, RuleChannels[best[1]], RuleBpcc[best[2]],
                RuleDepth[best[3]], RuleCdef[best[4]], RuleRemap[best[5]]);
        }
        return data;
    }

    // What the rule predicts: a ColorSpace name (null for none), or a refusal with the checks its
    // message names.
    private sealed record RuleOutcome(
        string? Name, string? Refusal, bool NameCheck = false, bool DepthCheck = false);

    // One reading of the colour channels: how many there are, and whether the last channel, the
    // one that can be deep, is among them.
    private sealed record RuleReading(int Count, bool HasLast);

    private static string RuleName(int components) =>
        components switch { 1 => "DeviceGray", 4 => "DeviceCMYK", _ => "DeviceRGB" };

    private static int RuleComponents(string name) =>
        name switch { "DeviceGray" => 1, "DeviceCMYK" => 4, _ => 3 };

    // The class summary's rule. The loader judges in this order, which the summary states in its
    // last sentences: the bpcc count first, then the colour specifications that may be used, then the
    // colour space of the file tried over the readings of the colour channels. extraBoxes is the
    // number of colr boxes beside the kind's that count and name no space (a METH 1 box of 4 to 6
    // bytes).
    private static RuleOutcome RulePredict(
        RuleKind k, int nc, string bpcc, bool deep, string cdef, string remap, int extraBoxes = 0)
    {
        if (bpcc is "m1" or "p1")
            return new RuleOutcome(null, "count");
        if (k.BoxCount > 0 && !k.HasAllowedBox)
            return new RuleOutcome(null, "specification");

        var remapped = remap is "pclr" or "cmap-jpx";
        // The readings, every channel first. A cdef box that describes every channel has one
        // reading, the channels a type 0 entry names, a repeated entry counting once. A box that
        // leaves a channel undescribed has both.
        RuleReading[] readings = cdef switch
        {
            "none" => [new(nc, true)],
            "opacity" => [new(nc - 1, false)],
            "repeated" => [new(nc, true)],
            _ => [new(nc, true), new(nc - 1, false)],
        };
        // The 39-bit entry is the last channel (bpcc box) or every channel (the ihdr field, with no
        // bpcc box). A file whose channels are remapped is not read for depth.
        bool DepthBad(RuleReading r) =>
            !remapped && deep && (bpcc == "eq" ? r.HasLast : r.Count > 0);
        RuleReading? First(Func<RuleReading, bool> nameFits) =>
            readings.FirstOrDefault(r => nameFits(r) && (readings.Length == 1 || !DepthBad(r)));

        RuleOutcome Refused(Func<RuleReading, bool> nameFails) =>
            readings.Length == 1
                ? new RuleOutcome(null, "reading", nameFails(readings[0]),
                    !nameFails(readings[0]) && DepthBad(readings[0]))
                : new RuleOutcome(null, "reading", readings.Any(nameFails), readings.Any(DepthBad));

        // A reading is kept under a name or a space; one reading is judged on depth after that.
        RuleOutcome Kept(RuleReading r, string? name) =>
            readings.Length == 1 && DepthBad(r)
                ? new RuleOutcome(null, "reading", false, true)
                : new RuleOutcome(name, null);

        var enumerated = k.Enumerated;
        var last = enumerated.Length > 0 ? enumerated[^1] : (int?)null;
        var named = last switch { 16 => "DeviceRGB", 17 => "DeviceGray", _ => RuleName(nc) };
        var namedComponents = RuleComponents(named);

        if (enumerated.Any(e => e is 12 or 16 or 17))
        {
            if (remapped)
                return new RuleOutcome(named, null);
            var cmyk = enumerated.Contains(12);
            if (First(r => r.Count == namedComponents) is { } byName)
                return Kept(byName, named);
            if (cmyk && First(r => r.Count == 4) is { } byCmyk)
                return Kept(byCmyk, "DeviceCMYK");
            return Refused(r => r.Count != namedComponents && !(cmyk && r.Count == 4));
        }

        if (k.BoxCount + extraBoxes == 1 && (k.Icc is not null || enumerated.Length == 1))
        {
            if (remapped)
                return new RuleOutcome(null, null);
            int? components = k.Icc is not null ? k.IccComponents : 3;
            // A reading with no colour channel fits no space, whether or not the space has a count.
            bool SpaceFits(RuleReading r) =>
                r.Count > 0 && (components is null || r.Count == components);
            if (First(SpaceFits) is { } bySpace)
                return Kept(bySpace, null);
            if (First(r => r.Count == namedComponents) is { } byName)
                return Kept(byName, named);
            return Refused(r => !(SpaceFits(r) || r.Count == namedComponents));
        }

        if (remapped)
            return new RuleOutcome(named, null);
        if (First(r => r.Count == namedComponents) is { } kept)
            return Kept(kept, named);
        return Refused(r => r.Count != namedComponents);
    }

    private static byte[] RuleFile(
        RuleKind k, int nc, string bpcc, bool deep, string cdef, string remap)
    {
        byte[]? bpccBytes = bpcc switch
        {
            "absent" => null,
            "m1" => BpccOf(nc - 1, deep),
            "eq" => BpccOf(nc, deep),
            _ => BpccOf(nc + 1, deep),
        };
        (int, int, int)[]? entries = cdef switch
        {
            "none" => null,
            "opacity" =>
                [.. Enumerable.Range(0, nc).Select(c => c < nc - 1 ? (c, 0, c + 1) : (c, 1, 0))],
            "missing" => [.. Enumerable.Range(0, nc - 1).Select(c => (c, 0, c + 1))],
            _ => [.. Enumerable.Range(0, nc).Select(c => (c, 0, c + 1)), (0, 0, 1)],
        };
        var jp2 = Jp2File(JpxCodestream(16, 16, nc), nc, null, bpccBytes,
            boxes: k.Boxes.Length == 0 ? null : k.Boxes, palette: remap == "pclr", cdef: entries,
            cmapOnly: remap is "cmap-jpx" or "cmap-jp2",
            rawColr: k.Icc is null ? null : [IccColr(k.Icc, k.IccLength)]);
        if (remap == "cmap-jpx")
            jp2 = Jp2WithBrand(jp2, "jpx ", "jpx ");
        // With no bpcc box the one depth of the file is the BPC field of the ihdr box.
        return bpcc == "absent" && deep ? WithIhdrDepth(jp2, 39) : jp2;
    }

    [Theory]
    [MemberData(nameof(RuleCases))]
    public void Iso32000_2_7_4_9_TheClassSummaryRulePredictsTheColorSpaceOrTheRefusalOfEveryPair(
        string kind, int channels, string bpcc, string depth, string cdef, string remap)
    {
        var k = RuleKinds.Single(x => x.Id == kind);
        var expected = RulePredict(k, channels, bpcc, depth == "39", cdef, remap);
        var jp2 = RuleFile(k, channels, bpcc, depth == "39", cdef, remap);
        if (expected.Refusal is null)
        {
            var colourSpace = JpxImageLoader.Load(jp2).BuildStream().Dictionary
                .Get(new PdfName("ColorSpace")) as PdfName;
            Assert.Equal(expected.Name, colourSpace?.Value);
            return;
        }

        var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
        const string countText = "its bpcc box has";
        const string specificationText = "colour specification";
        const string nameText = "shall match the components of the colour space";
        const string depthText = "bits deep";
        Assert.Equal(expected.Refusal == "count", e.Message.Contains(countText));
        if (expected.Refusal == "specification")
        {
            Assert.Contains(specificationText, e.Message);
            Assert.DoesNotContain(countText, e.Message);
        }
        else if (expected.Refusal == "reading")
        {
            Assert.Equal(expected.NameCheck, e.Message.Contains(nameText));
            Assert.Equal(expected.DepthCheck, e.Message.Contains(depthText));
        }
    }

    // The colr boxes of the second theory, with a box that may be too short to read beside them.
    private static readonly string[] ShortBoxes =
        ["none", "two-before", "two-after", "three-after", "meth1-six-before", "meth1-six-after"];

    private static readonly string[] ShortKinds =
        ["e16", "e17", "e12", "e18", "e14", "icc-rgb", "icc-gray", "icc-cmyk", "icc-xxxx", "icc-short",
            "icc-cmyk-e16", "e12-e16", "e18-e20", "no-colr", "icc-lab", "icc-hsv", "icc-2clr", "icc-5clr"];

    private static RuleKind ShortKind(string id) => id switch
    {
        "icc-lab" => new(id, [], "Lab "),
        "icc-hsv" => new(id, [], "HSV "),
        "icc-2clr" => new(id, [], "2CLR"),
        "icc-5clr" => new(id, [], "5CLR"),
        _ => RuleKinds.Single(x => x.Id == id),
    };

    public static TheoryData<string> ShortKindCases()
    {
        var data = new TheoryData<string>();
        foreach (var id in ShortKinds)
            data.Add(id);
        return data;
    }

    // Every colr kind crossed with 1 to 5 channels, three cdef boxes and every placement of a box
    // that is too short, with the bpcc box, the depth and the channel remapping fixed to pass through
    // (no bpcc box, 8 bits, none), so that each row reaches the colour-space rule. A box under 4 bytes
    // is not a box, and a METH 1 box of 6 bytes is a box that names no space.
    [Theory]
    [MemberData(nameof(ShortKindCases))]
    public void Iso32000_2_7_4_9_TheClassSummaryRuleHoldsBesideABoxTooShortToRead(string kindId)
    {
        var k = ShortKind(kindId);
        var failures = new List<string>();
        foreach (var nc in new[] { 1, 2, 3, 4, 5 })
        {
            foreach (var cdef in new[] { "none", "opacity", "missing" })
            {
                foreach (var placement in ShortBoxes)
                {
                    var extra = placement.StartsWith("meth1-six", StringComparison.Ordinal) ? 1 : 0;
                    var expected = RulePredict(k, nc, "absent", false, cdef, "none", extra);
                    var plain = RuleFile(k, nc, "absent", false, cdef, "none");
                    var jp2 = ShortBoxFile(k, nc, cdef, placement);
                    var label = $"{kindId} nc={nc} cdef={cdef} {placement}";
                    try
                    {
                        if (expected.Refusal is null)
                        {
                            var name = (JpxImageLoader.Load(jp2).BuildStream().Dictionary
                                .Get(new PdfName("ColorSpace")) as PdfName)?.Value;
                            if (name != expected.Name)
                                failures.Add($"{label}: wrote {name ?? "none"}, expected {expected.Name ?? "none"}");
                        }
                        else
                        {
                            var e = Assert.Throws<InvalidDataException>(() => JpxImageLoader.Load(jp2));
                            if (e.Message.Contains("its bpcc box has"))
                                failures.Add($"{label}: refused for the bpcc count");
                        }
                    }
                    catch (Exception ex) when (ex is Xunit.Sdk.XunitException or InvalidDataException)
                    {
                        failures.Add($"{label}: {ex.GetType().Name}");
                    }

                    // A box under 4 bytes changes nothing against the same file without it.
                    if (extra == 0 && placement != "none")
                        Assert.Equal(Outcome(plain), Outcome(jp2));
                }
            }
        }

        Assert.Empty(failures);

        static string Outcome(byte[] file)
        {
            try
            {
                var image = JpxImageLoader.Load(file);
                return ((image.BuildStream().Dictionary.Get(new PdfName("ColorSpace")) as PdfName)?.Value ?? "none")
                    + "/" + image.Jp2Findings;
            }
            catch (InvalidDataException e)
            {
                return "refused: " + e.Message;
            }
        }
    }

    private static byte[] ShortBoxFile(RuleKind k, int nc, string cdef, string placement)
    {
        List<byte[]> raw =
        [
            .. k.Boxes.Select(b => (byte[])[(byte)b.Method, 0, 0, 0, 0, 0, (byte)b.Value]),
            .. k.Icc is null ? [] : new[] { IccColr(k.Icc, k.IccLength) },
        ];
        byte[] box = placement switch
        {
            "two-before" or "two-after" => [1, 0],
            "three-after" => [1, 0, 0],
            "none" => [],
            _ => [1, 0, 0, 0, 0, 0],
        };
        if (placement.EndsWith("before", StringComparison.Ordinal))
            raw.Insert(0, box);
        else if (placement != "none")
            raw.Add(box);
        (int, int, int)[]? entries = cdef switch
        {
            "none" => null,
            "opacity" =>
                [.. Enumerable.Range(0, nc).Select(c => c < nc - 1 ? (c, 0, c + 1) : (c, 1, 0))],
            _ => [.. Enumerable.Range(0, nc - 1).Select(c => (c, 0, c + 1))],
        };
        return Jp2File(JpxCodestream(16, 16, nc), nc, null, cdef: entries, rawColr: [.. raw]);
    }
}
