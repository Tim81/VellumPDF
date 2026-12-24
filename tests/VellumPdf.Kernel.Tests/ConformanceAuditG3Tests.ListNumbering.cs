// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using VellumPdf.Canvas;
using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Encryption;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using VellumPdf.Layout.Rendering;
using VellumPdf.Signing;
using VellumPdf.TestSupport;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG3Support;

namespace VellumPdf.Kernel.Tests;

// ListNumbering on the L of an ordered list (#515): ISO 14289-1 7.6 and ISO 32000-1 14.8.5.5, Table 347.
// The attribute is written under PDF/UA-1 only; every other save keeps the bytes it had.
public sealed partial class ConformanceAuditG3Tests
{
    // The L elements of the "ordered-lists" fixture, in document order: decimal, alpha, roman,
    // unordered, captioned roman, empty alpha, nested decimal, then the split decimal list.
    private static readonly string?[] ListNumberingOfOrderedListsFixture =
    [
        "Decimal", "LowerAlpha", "LowerRoman", null, "LowerRoman", "LowerAlpha", "Decimal", "Decimal",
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
        var (scan, structure) = Read(pdf);

        // The construct: eight L elements, the last a list the page end splits.
        var lists = structure.OfType("L").ToList();
        Assert.Equal(ListNumberingOfOrderedListsFixture.Length, lists.Count);
        var body = Assert.Single(Assert.Single(lists[^1].Children).Children, c => c.Type == "LBody");
        Assert.Equal(2, SequencesOf(scan, Assert.Single(body.Children)).Select(s => s.Page).Distinct().Count());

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
        var bytes = Save(G3Fixtures.Probe(claim, G3Fixtures.OrderedLists, tagged: true));
        using var pdf = new Pdf(bytes);
        var (_, structure) = Read(pdf);

        Assert.Equal(ListNumberingOfOrderedListsFixture.Length, structure.OfType("L").Count());
        Assert.All(structure.All, e => Assert.Null(e.Dict.Get(N("A"))));
        Assert.DoesNotContain("ListNumbering", System.Text.Encoding.Latin1.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void Iso14289_1_7_6_AnOrderedListWithACaptionCarriesTheAttributeOnItsL()
    {
        using var pdf = new Pdf(G3Fixtures.File("ordered-lists", PdfConformance.PdfUA1));
        var (_, structure) = Read(pdf);
        var captioned = Assert.Single(structure.OfType("L"), l => l.Children.Any(c => c.Type == "Caption"));
        Assert.Equal("LowerRoman", ListNumberingOf(pdf, captioned));
    }

    [Fact]
    public void Iso14289_1_7_6_AnUntaggedDocumentWritesNoLAndNoAttribute()
    {
        var bytes = Save(G3Fixtures.Probe(PdfConformance.None, G3Fixtures.OrderedLists, tagged: false));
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
        Assert.Equal("•", new ListElement((ListStyle)99).FormatMarker(1));
    }

    [Fact]
    public void Iso14289_1_7_6_AListBesideARendererOfTheCallersOwnCarriesTheAttribute()
    {
        // With a renderer this library does not own in the document, a twin of each ListRenderer lays it out.
        var doc = G3Fixtures.Probe(PdfConformance.PdfUA1, (d, font) =>
        {
            var st = new VellumPdf.Layout.Core.TextStyle { FontRef = font, FontSize = 11 };
            d.Add(new CallersRenderer(new ListRenderer(new ListElement(ListStyle.OrderedRoman) { DefaultStyle = st }.Add("a", st))));
            d.Add(new ListElement(ListStyle.OrderedDecimal) { DefaultStyle = st }.Add("b", st));
            d.Add(new ListElement(ListStyle.OrderedAlpha) { DefaultStyle = st }.Add("c", st));
        });
        using var pdf = new Pdf(Save(doc));
        var (_, structure) = Read(pdf);
        Assert.Equal(["LowerRoman", "Decimal", "LowerAlpha"], structure.OfType("L").Select(l => ListNumberingOf(pdf, l)));
    }

    private sealed class CallersRenderer(IRenderer inner) : IRenderer
    {
        public LayoutResult Layout(LayoutContext context) => inner.Layout(context);

        public void Draw(DrawContext context) => inner.Draw(context);
    }

    [Theory]
    [InlineData(PdfConformance.PdfUA1, PdfConformance.None, "Decimal")]
    [InlineData(PdfConformance.None, PdfConformance.PdfUA1, null)]
    public void Iso14289_1_7_6_AListDrawnByTheCallerKeepsWhatTheClaimAtDrawDecided(
        PdfConformance atDraw, PdfConformance atSave, string? expected)
    {
        using var doc = KernelDocument(atDraw);
        DrawList(doc, doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("DejaVuSans.ttf")), ListStyle.OrderedDecimal);
        doc.Conformance = atSave;

        using var pdf = new Pdf(Save(doc));
        Assert.Equal(expected, ListNumberingOf(pdf, Assert.Single(ReadStructure(pdf).OfType("L"))));
    }

    // ── The save paths ───────────────────────────────────────────────────────────────────────────

    public enum ListSavePath
    {
        Save,
        SaveAsync,
        ObjectStreams,
        Encrypted,
        Sign,
        SignAsync,
        Linearize,
        PrepareForSigning,
    }

    public static TheoryData<ListSavePath, PdfConformance> ListSavePathCells()
    {
        var cells = new TheoryData<ListSavePath, PdfConformance>();
        foreach (var path in Enum.GetValues<ListSavePath>())
        {
            foreach (var claim in new[] { PdfConformance.PdfUA1, PdfConformance.PdfA2b, PdfConformance.None })
            {
                if (path != ListSavePath.Encrypted || claim != PdfConformance.PdfA2b)
                    cells.Add(path, claim);
            }
        }

        return cells;
    }

    /// <summary>
    /// Every save path under PDF/UA-1, PDF/A-2b and no claim. <c>Linearize</c> and <c>PrepareForSigning</c> have no
    /// member on the layout document, so those two cells draw the lists on a Kernel document with
    /// <c>ListRenderer</c>. Cells that do not apply: <c>Encrypted</c> under PDF/A-2b, which the save refuses
    /// (ISO 19005-2 allows no encryption); and incremental append and <c>SaveDecrypted</c>, which rewrite a file
    /// that exists and neither draw a list nor build a structure tree.
    /// </summary>
    [Theory]
    [MemberData(nameof(ListSavePathCells))]
    public async Task Iso14289_1_7_6_EverySavePathWritesListNumberingUnderUaOneOnly(ListSavePath path, PdfConformance claim)
    {
        var onKernel = path is ListSavePath.Linearize or ListSavePath.PrepareForSigning;
        var bytes = onKernel ? SaveListsOnAKernelDocument(path, claim) : await SaveListsOnALayoutDocument(path, claim);
        var ordered = onKernel ? ["Decimal", "LowerAlpha", "LowerRoman", null] : ListNumberingOfOrderedListsFixture;

        using var pdf = new Pdf(bytes, path == ListSavePath.Encrypted ? "u" : null);
        var lists = ReadStructure(pdf).OfType("L").ToList();
        var expected = claim == PdfConformance.PdfUA1 ? ordered : new string?[ordered.Length];
        Assert.Equal(expected, lists.Select(l => ListNumberingOf(pdf, l)));
    }

    private static async Task<byte[]> SaveListsOnALayoutDocument(ListSavePath path, PdfConformance claim)
    {
        var doc = G3Fixtures.Probe(claim, G3Fixtures.OrderedLists, tagged: true);
        using var ms = new MemoryStream();
        var token = TestContext.Current.CancellationToken;
        switch (path)
        {
            case ListSavePath.Save:
                doc.Save(ms);
                break;
            case ListSavePath.SaveAsync:
                await doc.SaveAsync(ms, token);
                break;
            case ListSavePath.ObjectStreams:
                doc.UseObjectStreams = true;
                doc.Save(ms);
                break;
            case ListSavePath.Encrypted:
                doc.Encrypt(new PdfEncryptionSettings { UserPassword = "u", OwnerPassword = "o" });
                doc.Save(ms);
                break;
            case ListSavePath.Sign:
                doc.Sign(ms, ListSignature());
                break;
            case ListSavePath.SignAsync:
                await doc.SignAsync(ms, ListSignature(), token);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(path));
        }

        return ms.ToArray();
    }

    private static byte[] SaveListsOnAKernelDocument(ListSavePath path, PdfConformance claim)
    {
        using var doc = KernelDocument(claim);
        var font = doc.UseTrueTypeFont(EmbeddedFontFixtures.Load("DejaVuSans.ttf"));
        foreach (var style in new[] { ListStyle.OrderedDecimal, ListStyle.OrderedAlpha, ListStyle.OrderedRoman, ListStyle.Unordered })
            DrawList(doc, font, style);

        if (path == ListSavePath.PrepareForSigning)
            return doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });

        doc.Linearize = true;
        return Save(doc);
    }

    private static PdfDocument KernelDocument(PdfConformance claim)
    {
        var doc = new PdfDocument
        {
            Conformance = claim,
            Tagged = true,
            Timestamp = Pinned,
            DocumentId = new byte[16],
            Language = "en-US",
        };
        doc.Info.Title = "Lists";
        return doc;
    }

    private static void DrawList(PdfDocument doc, VellumPdf.Layout.Core.FontReference font, ListStyle style)
    {
        var st = new VellumPdf.Layout.Core.TextStyle { FontRef = font, FontSize = 11 };
        var renderer = new ListRenderer(new ListElement(style) { DefaultStyle = st }.Add("item", st));
        var page = doc.AddPage(new PdfRectangle(0, 0, 400, 500));
        var canvas = new PdfCanvas(page);
        renderer.Layout(new LayoutContext(new LayoutBox(40, 40, 320, 420)));
        renderer.Draw(new DrawContext(canvas, new LayoutBox(0, 0, 400, 500), new RendererContext(page, doc), doc, page));
        canvas.Finish();
    }

    private static readonly Lazy<X509Certificate2> ListCertificate = new(() =>
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=VellumPdf lists", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(Pinned.AddDays(-1), Pinned.AddYears(1));
    });

    private static PdfSignatureSettings ListSignature() => new() { Certificate = ListCertificate.Value, SigningTime = Pinned };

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
        var l = new PdfStructElem("L") { ListNumbering = "Square" };
        var e = Assert.Throws<ArgumentException>(() => l.ListNumbering = name);
        Assert.Equal("value", e.ParamName);
        Assert.Equal("Square", l.ListNumbering);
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
