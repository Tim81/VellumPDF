// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Layout.Elements;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;

namespace VellumPdf.Kernel.Tests;

// ListNumbering on the L of an ordered list (#515): ISO 14289-1 7.6 and ISO 32000-1 14.8.5.5, Table 347.
// The attribute is written under PDF/UA-1 only; every other save keeps the bytes it had.
public sealed partial class ConformanceAuditG3Tests
{
    // The L elements of the "ordered-lists" fixture, in document order: decimal, alpha, roman,
    // unordered, captioned roman, empty alpha, nested decimal, then the two pieces of the split decimal list.
    private static readonly string?[] ListNumberingOfOrderedListsFixture =
    [
        "Decimal", "LowerAlpha", "LowerRoman", null, "LowerRoman", "LowerAlpha", "Decimal", "Decimal", "Decimal",
    ];

    private static string? ListNumberingOf(Pdf pdf, Elem l)
    {
        if (l.Dict.Get(N("A")) is not { } a)
            return null;
        var attrs = pdf.Dict(a);
        Assert.Equal(["ListNumbering", "O"], attrs.Entries.Select(e => e.Key.Value).Order(StringComparer.Ordinal));
        Assert.Equal("List", Assert.IsType<PdfName>(attrs.Get(N("O"))).Value);
        return Assert.IsType<PdfName>(attrs.Get(N("ListNumbering"))).Value;
    }

    [Fact]
    public void Iso14289_1_7_6_EveryLOfAnOrderedListCarriesTheListNumberingOfItsStyleAndAnUnorderedOneCarriesNone()
    {
        using var pdf = new Pdf(G3Fixtures.File("ordered-lists", PdfConformance.PdfUA1));
        var (_, structure) = Read(pdf);

        // The construct: nine L elements, the last two the pieces of one list the page end splits.
        var lists = structure.OfType("L").ToList();
        Assert.Equal(ListNumberingOfOrderedListsFixture.Length, lists.Count);
        Assert.Equal(2, lists[^2..].Count(l => l.Children.Count == 1));

        Assert.Equal(ListNumberingOfOrderedListsFixture, lists.Select(l => ListNumberingOf(pdf, l)));

        // Nothing but the List owner's attribute object is written, and only on an L.
        Assert.All(structure.All.Where(e => e.Dict.Get(N("A")) is not null), e => Assert.Equal("L", e.Type));
    }

    [Theory]
    [InlineData(PdfConformance.None)]
    [InlineData(PdfConformance.PdfA2b)]
    [InlineData(PdfConformance.PdfA2u)]
    [InlineData(PdfConformance.PdfA2a)]
    public void Iso14289_1_7_6_NoOtherClaimWritesAListNumberingAttribute(PdfConformance claim)
    {
        // Tagged, so the L elements exist; the claim alone decides.
        var bytes = Save(G3Fixtures.Probe(claim, (d, f) => G3Fixtures.OrderedLists(d, f, caption: false), tagged: true));
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);

        Assert.Equal(ListNumberingOfOrderedListsFixture.Length, structure.OfType("L").Count());
        Assert.All(structure.All, e => Assert.Null(e.Dict.Get(N("A"))));
        Assert.DoesNotContain("ListNumbering", System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Iso14289_1_7_6_AnOrderedListWithACaptionCarriesTheAttributeOnItsL()
    {
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, f) => G3Fixtures.OrderedLists(d, f, caption: true));
        using var pdf = new Pdf(Save(doc));
        var (_, structure) = Read(pdf);
        var captioned = Assert.Single(structure.OfType("L"), l => l.Children.Any(c => c.Type == "Caption"));
        Assert.Equal("LowerRoman", ListNumberingOf(pdf, captioned));
    }

    [Fact]
    public void Iso14289_1_7_6_AnUntaggedDocumentWritesNoLAndNoAttribute()
    {
        var bytes = Save(G3Fixtures.Probe(PdfConformance.None, (d, f) => G3Fixtures.OrderedLists(d, f, caption: false), tagged: false));
        Assert.DoesNotContain("ListNumbering", System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain("/StructTreeRoot", System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Iso14289_1_7_6_AListStyleTheEnumerationDoesNotNameDrawsBulletsAndWritesNoAttribute()
    {
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var st = new VellumPdf.Layout.Core.TextStyle { FontRef = font, FontSize = 11 };
            d.Add(new ListElement((ListStyle)99) { DefaultStyle = st }.Add("a", st));
        });
        using var pdf = new Pdf(Save(doc));
        var (_, structure) = Read(pdf);
        var list = Assert.Single(structure.OfType("L"));
        Assert.Null(list.Dict.Get(N("A")));
    }

    // ── The Kernel member ────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("None")]
    [InlineData("Disc")]
    [InlineData("Circle")]
    [InlineData("Square")]
    [InlineData("Decimal")]
    [InlineData("UpperRoman")]
    [InlineData("LowerRoman")]
    [InlineData("UpperAlpha")]
    [InlineData("LowerAlpha")]
    public void PdfStructElem_ListNumbering_AcceptsEachTable347NameAndWritesIt(string name)
    {
        using var pdf = new Pdf(Save(KernelListDocument(l => l.ListNumbering = name)));
        var l = Assert.Single(ReadStructure(pdf).OfType("L"));
        Assert.Equal(name, ListNumberingOf(pdf, l));
    }

    [Theory]
    [InlineData("Ordered")]
    [InlineData("Unordered")]
    [InlineData("Description")]
    [InlineData("decimal")]
    [InlineData("DECIMAL")]
    [InlineData(" Decimal")]
    [InlineData("Decimal ")]
    [InlineData("")]
    public void PdfStructElem_ListNumbering_RefusesAnyOtherNameAtTheCall(string name)
    {
        var l = new PdfStructElem("L");
        var e = Assert.Throws<ArgumentException>(() => l.ListNumbering = name);
        Assert.Equal("value", e.ParamName);
        Assert.Null(l.ListNumbering);
    }

    [Theory]
    [InlineData("P")]
    [InlineData("LI")]
    [InlineData("Table")]
    [InlineData("l")]
    public void PdfStructElem_ListNumbering_RefusesAnElementThatIsNotAnLAtTheCall(string type)
    {
        var e = new PdfStructElem(type);
        Assert.Throws<InvalidOperationException>(() => e.ListNumbering = "Decimal");
        Assert.Null(e.ListNumbering);
        e.ListNumbering = null; // null is the default and is accepted on any element
    }

    [Fact]
    public void PdfStructElem_ListNumbering_NullClearsAndWritesNothing()
    {
        using var pdf = new Pdf(Save(KernelListDocument(l =>
        {
            l.ListNumbering = "Decimal";
            l.ListNumbering = null;
        })));
        Assert.Null(ReadStructure(pdf).OfType("L").Single().Dict.Get(N("A")));
    }

    [Fact]
    public void PdfStructElem_ListNumbering_WithATableAttributeWritesAnArrayOfTheTwoObjectsTableFirst()
    {
        // Only a hand-built tree gives an element both; the array form is 14.7.5.1's.
        var doc = new PdfDocument { Tagged = true, Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), DocumentId = new byte[16] };
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        canvas.Finish();
        var l = new PdfStructElem("L") { Page = page, ListNumbering = "Decimal", TableHeaderScope = "Column" };
        l.AddChild(new PdfStructElem("P") { Page = page, Mcid = mcid });
        doc.RegisterStructElem(l);

        using var pdf = new Pdf(Save(doc));
        var array = pdf.Array(ReadStructure(pdf).OfType("L").Single().Dict.Get(N("A")));
        Assert.Equal(2, array.Count);
        Assert.Equal("Table", Assert.IsType<PdfName>(pdf.Dict(array[0]).Get(N("O"))).Value);
        var list = pdf.Dict(array[1]);
        Assert.Equal("List", Assert.IsType<PdfName>(list.Get(N("O"))).Value);
        Assert.Equal("Decimal", Assert.IsType<PdfName>(list.Get(N("ListNumbering"))).Value);
    }

    private static PdfDocument KernelListDocument(Action<PdfStructElem> configure)
    {
        var doc = new PdfDocument { Tagged = true, Timestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), DocumentId = new byte[16] };
        var page = doc.AddPage();
        var canvas = new PdfCanvas(page);
        var mcid = canvas.BeginMarkedContent("P");
        canvas.EndMarkedContent();
        canvas.Finish();
        var l = new PdfStructElem("L") { Page = page };
        configure(l);
        l.AddChild(new PdfStructElem("P") { Page = page, Mcid = mcid });
        doc.RegisterStructElem(l);
        return doc;
    }
}
