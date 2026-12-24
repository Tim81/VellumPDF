// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using VellumPdf.Document;
using Scan = VellumPdf.Kernel.Tests.AuditScanner;

namespace VellumPdf.Kernel.Tests;

/// <summary>A structure element with an <see cref="PdfStructElem.Mcid"/> of 0 or more and no page (#904).</summary>
public sealed class McidWithoutPageTests
{
    private const string Fixable = " Nothing was written, and the document is unchanged: fix it and save again; a Layout Document has to be built again.";

    private static string Refusal(string type, int mcid, string alt = "") =>
        $"The {type} structure element with Mcid {mcid}{alt} has no Page. An Mcid numbers marked content on a page, and the file "
        + "names that page in the element's /Pg entry (ISO 32000-2, 14.7.2, Table 355; ISO 32000-1, 14.7.4.2 and Table 323). The "
        + "Page of a parent element is not taken over, so the MCID would name nothing and the file would not comply. Set its Page "
        + "to the page the content is drawn on, or set its Mcid to -1 if it has no marked content." + Fixable;

    public static TheoryData<PdfConformance, string, bool> Cases()
    {
        var cases = new TheoryData<PdfConformance, string, bool>();
        foreach (var claim in Enum.GetValues<PdfConformance>())
        {
            foreach (var path in new[] { "Save", "SaveAsync", "PrepareForSigning", "Linearize", "ObjectStreams" })
            {
                cases.Add(claim, path, false);
                cases.Add(claim, path, true);
            }
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnMcidWithoutAPageIsRefusedBeforeWritingAndSavesOnceThePageIsSet(PdfConformance claim, string path, bool underASect)
    {
        var doc = ForeignPageDocuments.New(claim, tagged: true);
        var page = doc.AddPage();
        var leaf = new PdfStructElem("P") { Mcid = 0 };
        if (underASect)
        {
            var sect = new PdfStructElem("Sect") { Page = page };
            sect.AddChild(leaf);
            doc.RegisterStructElem(sect);
        }
        else
        {
            doc.RegisterStructElem(leaf);
        }

        using var destination = new MemoryStream();
        var refusal = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(doc, path, destination));

        Assert.Equal(Refusal("P", 0), refusal.Message);
        Assert.Equal(0, destination.Length);
        Assert.Null(leaf.Page);

        leaf.Page = page;
        var bytes = ForeignPageDocuments.Write(doc, path, destination);
        Assert.NotEmpty(bytes);
        if (path == "Save")
            AssertNamesItsPage(bytes);
    }

    private static void AssertNamesItsPage(byte[] bytes)
    {
        var p = Scan.Parse(bytes);
        var leaf = p.ByNumber.Values.Single(o => o.Dict?.Name("Type") == "StructElem" && o.Dict.Name("S") == "P");
        var page = p.Get(Assert.IsType<Scan.PRef>(leaf.Dict!["Pg"]).Number);
        Assert.Equal("Page", page.Dict!.Name("Type"));
    }

    // An element with an Mcid takes no page from a child; its parent tree would hold no entry for it.
    [Fact]
    public void APageOnAChildIsNotTakenOver()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        var page = doc.AddPage();
        var parent = new PdfStructElem("P") { Mcid = 0 };
        parent.AddChild(new PdfStructElem("Span") { Page = page, Mcid = 1 });
        doc.RegisterStructElem(parent);

        AssertRefused(doc, Refusal("P", 0));
    }

    [Fact]
    public void ALeafBelowALeafIsRefused()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        var page = doc.AddPage();
        var parent = new PdfStructElem("P") { Page = page, Mcid = 0 };
        parent.AddChild(new PdfStructElem("Span") { Mcid = 1 });
        doc.RegisterStructElem(parent);

        AssertRefused(doc, Refusal("Span", 1));
    }

    [Fact]
    public void ALeafUnderTwoParentsIsRefusedForItsPageFirst()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        doc.AddPage();
        var leaf = new PdfStructElem("P") { Mcid = 0 };
        foreach (var parent in new[] { new PdfStructElem("Sect"), new PdfStructElem("Sect") })
        {
            parent.AddChild(leaf);
            doc.RegisterStructElem(parent);
        }

        AssertRefused(doc, Refusal("P", 0));
    }

    [Fact]
    public void ALeafInALoopIsRefusedForItsPageFirst()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        doc.AddPage();
        var outer = new PdfStructElem("Sect");
        var leaf = new PdfStructElem("P") { Mcid = 0 };
        outer.AddChild(leaf);
        leaf.AddChild(outer);
        doc.RegisterStructElem(outer);

        AssertRefused(doc, Refusal("P", 0));
    }

    [Fact]
    public void SettingTheMcidToMinusOneLetsTheDocumentSave()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        doc.AddPage();
        var leaf = new PdfStructElem("P") { Mcid = 0 };
        doc.RegisterStructElem(leaf);
        AssertRefused(doc, Refusal("P", 0));

        leaf.Mcid = -1;

        Assert.NotEmpty(ForeignPageDocuments.Write(doc));
    }

    private static void AssertRefused(PdfDocument doc, string message)
    {
        using var destination = new MemoryStream();
        var refusal = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(doc, "Save", destination));

        Assert.Equal(message, refusal.Message);
        Assert.Equal(0, destination.Length);
    }

    [Fact]
    public void TheMessageNamesTheAltTextWhereThereIsOne()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        doc.AddPage();
        doc.RegisterStructElem(new PdfStructElem("Figure") { Mcid = 7, AltText = "A chart" });

        var refusal = Assert.Throws<InvalidOperationException>(() => ForeignPageDocuments.Write(doc));

        Assert.Equal(Refusal("Figure", 7, " (AltText 'A chart')"), refusal.Message);
    }

    [Fact]
    public void AnElementWithoutAnMcidOrAPageIsSaved()
    {
        var doc = ForeignPageDocuments.New(tagged: true);
        doc.AddPage();
        doc.RegisterStructElem(new PdfStructElem("Sect"));

        Assert.Contains("/StructTreeRoot", Encoding.Latin1.GetString(ForeignPageDocuments.Write(doc)), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUntaggedDocumentWritesNoStructureTreeAndIsSaved()
    {
        var doc = ForeignPageDocuments.New();
        doc.AddPage();
        doc.RegisterStructElem(new PdfStructElem("P") { Mcid = 0 });

        Assert.DoesNotContain("/StructTreeRoot", Encoding.Latin1.GetString(ForeignPageDocuments.Write(doc)), StringComparison.Ordinal);
    }
}
