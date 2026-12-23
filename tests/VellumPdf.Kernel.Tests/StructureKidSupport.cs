// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using VellumPdf.Document;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Fixtures and readers for the content-kid tests (#604, #569). The readers go through
/// <see cref="AuditScanner"/>, which shares no code with the writer, so a kid is read as written:
/// an integer, a dictionary with its entries in file order, or a reference.
/// </summary>
internal static class StructureKidSupport
{
    internal static readonly DateTimeOffset Pinned = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    internal static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    internal static PdfDocument NewDoc(PdfConformance claim = PdfConformance.None)
    {
        var d = new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId, Conformance = claim, Tagged = true };
        d.Info.Title = "Kid tests";
        if (claim is PdfConformance.PdfUA1 or PdfConformance.PdfA2a)
            d.Language = "en-US";
        return TestFormFont.WhenClaimed(d);
    }

    internal static byte[] Save(PdfDocument d)
    {
        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    internal static PdfRectangle Box(double y) => new(72, y, 272, y + 20);

    // ── Readers ────────────────────────────────────────────────────────────────────────

    internal static List<Scan.Obj> Elements(this Scan.Parsed p) =>
        [.. p.Objects.Where(o => o.Dict?.Name("Type") == "StructElem")];

    internal static Scan.Obj Elem(this Scan.Parsed p, string type) =>
        p.Elements().Single(o => o.Dict!.Name("S") == type);

    internal static List<Scan.Obj> ElemsOf(this Scan.Parsed p, string type) =>
        [.. p.Elements().Where(o => o.Dict!.Name("S") == type)];

    /// <summary>The kids of <paramref name="elem"/> as written: a single value is a list of one, no K is an empty list.</summary>
    internal static List<object?> Kids(this Scan.Parsed p, Scan.Obj elem) => elem.Dict!["K"] switch
    {
        null => [],
        List<object?> list => list,
        var single => [single],
    };

    internal static bool KidsAreAnArray(this Scan.Obj elem) => elem.Dict!["K"] is List<object?>;

    internal static int Int(object? value) =>
        int.Parse(Assert.IsType<Scan.PNum>(value).Raw, CultureInfo.InvariantCulture);

    internal static int Ref(object? value) => Assert.IsType<Scan.PRef>(value).Number;

    internal static Scan.PDict StructRoot(this Scan.Parsed p) =>
        Assert.IsType<Scan.PDict>(p.Resolve(p.Catalog["StructTreeRoot"]));

    /// <summary>The flat /Nums of the parent tree, in file order: each key with its value (a reference).</summary>
    internal static List<(int Key, object? Value)> ParentTree(this Scan.Parsed p)
    {
        var tree = Assert.IsType<Scan.PDict>(p.Resolve(p.StructRoot()["ParentTree"]));
        var nums = Assert.IsType<List<object?>>(tree["Nums"]);
        Assert.Equal(0, nums.Count % 2);
        var result = new List<(int, object?)>();
        for (var i = 0; i < nums.Count; i += 2)
            result.Add((Int(nums[i]), nums[i + 1]));
        return result;
    }

    /// <summary>The object numbers the parent-tree array of a page holds, by MCID; a hole is -1.</summary>
    internal static List<int> PageArray(this Scan.Parsed p, object? value) =>
        [.. Assert.IsType<List<object?>>(p.Resolve(value)).Select(v => v is Scan.PRef r ? r.Number : -1)];

    internal static int NextKey(this Scan.Parsed p) => Int(p.StructRoot()["ParentTreeNextKey"]);

    internal static Scan.Obj PageObj(this Scan.Parsed p, int index) =>
        p.Objects.Where(o => o.Dict?.Name("Type") == "Page").ElementAt(index);

    /// <summary>The object numbers a page's /Annots holds, in file order.</summary>
    internal static List<int> AnnotNumbers(this Scan.Parsed p, int pageIndex) =>
        [.. Assert.IsType<List<object?>>(p.Resolve(p.PageObj(pageIndex).Dict!["Annots"])).Select(Ref)];

    internal static Scan.PDict KidDict(this Scan.Parsed p, object? kid) =>
        Assert.IsType<Scan.PDict>(kid);
}
