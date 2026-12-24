// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Annotations;
using VellumPdf.Document;
using VellumPdf.Forms;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// Pins the bytes of tagged documents that use none of the content-kid members of
/// <see cref="PdfStructElem"/> (#604, #569). The hashes were recorded on the commit before those
/// members existed, so a difference means a document that does not use them came out differently. The signed file's hash
/// was recorded again after #829 changed the form of the signature date, and that of
/// <c>form-pdfa2a</c> after #776 changed the appearance dictionary of its push button. Those two were
/// recorded again after #671, which leaves ZapfDingbats out of a form under a claim.
/// They were recorded once more when they took a form font, which is written into the file.
/// Each is the SHA-256 of the file after <see cref="CatalogGoldenTests.NormalisedSha256"/>, which
/// drops what depends on the runtime's compressor and on byte offsets and keeps every object
/// number, every dictionary key and every ParentTree entry.
/// <para>None of these documents is linearized or written with object streams. The normalisation masks the hint
/// tables and the xref stream, which is where a linearization defect would show, so a pin of a linearized file would
/// also run <c>qpdf --check</c> and assert on its output text; <c>StructureKidRoundOneTests</c> does that for the
/// kid members.</para>
/// </summary>
public sealed class StructureKidPinTests
{
    private static readonly DateTimeOffset Pinned = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    private static PdfDocument New(PdfConformance claim = PdfConformance.None, bool tagged = true)
    {
        var d = TestFormFont.WhenClaimed(
            new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId, Conformance = claim, Tagged = tagged });
        d.Info.Title = "R1 pin";
        if (claim is PdfConformance.PdfUA1 or PdfConformance.PdfA2a)
            d.Language = "en-US";
        return d;
    }

    private static byte[] Save(PdfDocument d)
    {
        using var ms = new MemoryStream();
        d.Save(ms);
        return ms.ToArray();
    }

    private static byte[] Sign(PdfDocument d) =>
        d.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });

    private static PdfDocument Paragraph()
    {
        var d = New();
        var page = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = 0 });
        return d;
    }

    private static PdfDocument Table()
    {
        var d = New();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var table = new PdfStructElem("Table");
        var head = table.AddChild(new PdfStructElem("TR"));
        head.AddChild(new PdfStructElem("TH") { Page = p1, Mcid = 0, TableHeaderScope = "Column" });
        head.AddChild(new PdfStructElem("TH") { Page = p1, Mcid = 1, TableHeaderScope = "Column", TableColSpan = 2 });
        var row = table.AddChild(new PdfStructElem("TR"));
        row.AddChild(new PdfStructElem("TD") { Page = p2, Mcid = 0, TableRowSpan = 2 });
        row.AddChild(new PdfStructElem("TD") { Page = p2, Mcid = 1 });
        d.RegisterStructElem(table);
        return d;
    }

    private static PdfDocument List()
    {
        var d = New();
        var page = d.AddPage();
        var list = new PdfStructElem("L");
        for (var i = 0; i < 2; i++)
        {
            var item = list.AddChild(new PdfStructElem("LI"));
            item.AddChild(new PdfStructElem("Lbl") { Page = page, Mcid = 2 * i });
            item.AddChild(new PdfStructElem("LBody") { Page = page, Mcid = 2 * i + 1 });
        }

        d.RegisterStructElem(list);
        return d;
    }

    private static PdfDocument Figure()
    {
        var d = New(PdfConformance.PdfA2a);
        var page = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("Figure") { Page = page, Mcid = 0, AltText = "A figure", Language = "en" });
        return d;
    }

    private static PdfDocument Heading()
    {
        var d = New();
        var page = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("H1") { Page = page, Mcid = 0 });
        d.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = 1 });
        return d;
    }

    // Outside the page, which ISO 14289-1, 7.18.1 exempts, so that a PDF/UA-1 save writes the unreferenced link (#745).
    private static readonly PdfRectangle OffPage = new(700, 700, 800, 720);

    private static PdfDocument TaggedPageWithLink()
    {
        var d = New(PdfConformance.PdfUA1);
        var page = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = 0 });
        d.RegisterLinkAnnotation(page, new PdfLinkAnnotation { Rect = OffPage, Uri = "https://example.com/" });
        return d;
    }

    private static PdfDocument PdfA2aForm()
    {
        var d = New(PdfConformance.PdfA2a);
        var page = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = 0 });
        d.AddTextField(page, "text", new PdfRectangle(72, 600, 272, 620), "Hello");
        d.AddCheckBox(page, "check", new PdfRectangle(72, 560, 92, 580), true);
        d.AddRadioButtonGroup("radio", [new RadioOption(page, new PdfRectangle(72, 520, 92, 540), "A"), new RadioOption(page, new PdfRectangle(72, 490, 92, 510), "B")], "B");
        d.AddChoiceField(page, "combo", new PdfRectangle(72, 450, 272, 470), ["x", "y"], "y");
        d.AddPushButton(page, "push", new PdfRectangle(72, 410, 172, 430), "Go");
        return d;
    }

    // Page 2's element is registered before page 1's: page keys follow the walk, not page order (CollectPages).
    private static PdfDocument PagesOutOfOrder()
    {
        var d = New();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        d.RegisterStructElem(new PdfStructElem("P") { Page = p2, Mcid = 0 });
        d.RegisterStructElem(new PdfStructElem("P") { Page = p1, Mcid = 0 });
        return d;
    }

    // A grouping element with Page set and no leaf: it gets an empty ParentTree array and a StructParents key.
    private static PdfDocument GroupWithPageAndNoLeaf()
    {
        var d = New();
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var sect = new PdfStructElem("Sect") { Page = p1 };
        sect.AddChild(new PdfStructElem("P") { Page = p2, Mcid = 0 });
        d.RegisterStructElem(sect);
        return d;
    }

    // The shipped rule: an element with Mcid >= 0 writes /K mcid and ignores its Children.
    private static PdfDocument McidIgnoresChildren()
    {
        var d = New();
        var page = d.AddPage();
        var th = new PdfStructElem("TH") { Page = page, Mcid = 0 };
        th.AddChild(new PdfStructElem("P") { Page = page, Mcid = 1 });
        d.RegisterStructElem(th);
        return d;
    }

    private static PdfDocument Signed()
    {
        var d = New(PdfConformance.PdfUA1);
        var p1 = d.AddPage();
        var p2 = d.AddPage();
        var sect = new PdfStructElem("Sect");
        sect.AddChild(new PdfStructElem("P") { Page = p2, Mcid = 0 });
        sect.AddChild(new PdfStructElem("P") { Page = p1, Mcid = 0 });
        d.RegisterStructElem(sect);
        d.RegisterLinkAnnotation(p1, new PdfLinkAnnotation { Rect = OffPage, Uri = "https://example.com/" });
        d.AddTextField(p1, "text", new PdfRectangle(72, 600, 272, 620), "Hello");
        return FormTagging.ForUa1(d, ("text", null));
    }

    private static readonly Dictionary<string, (Func<PdfDocument> Build, bool Sign, string Sha)> Pins = new()
    {
        ["paragraph"] = (Paragraph, false, "AD625BB5FCEF0099F7BC3FE1E7F8258A40B471BC34619398E10986F25E302D0E"),
        ["table"] = (Table, false, "A574BC47C3C0A17394D6E730DE24A74E4645EDB52E7099B184D3EDD98AABAF15"),
        ["list"] = (List, false, "768B1C1AD0CC1E1293C12207516176B27B7442FA97F3BE29A355EF5BFE1677B5"),
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["figure-pdfa2a"] = (Figure, false, "4346F16BF70D6FDB305D840E7DF010D39A6BC84D5747B465483CCEBD94AEE9EB"),
        ["heading"] = (Heading, false, "744A878739B5C64F15FA683DA4231AF6B31E9AFD47D94AE6186326AC954F3B70"),
        // link-ua1 and signed-ua1 hold a link that 7.18.1 exempts, so that a PDF/UA-1 save writes it (#745). The
        // link-ua1 value is what main writes for the same document. signed-ua1 still has the value of main's document,
        // whose link is on the page; with the link off the page its value has to come from a run.
        ["link-ua1"] = (TaggedPageWithLink, false, "828398A65D525EF0EAF0612FCD9A70D5D58D4A107FA414A09ED74864517D5C00"),
        // Recorded again after #776: the push button's /AP /N is a subdictionary with the state /Off, and the widget has /AS /Off.
        ["form-pdfa2a"] = (PdfA2aForm, false, "3B15448CB921701417D0B894BAF3AC652EB550B86BA17C8D2CA7B7AC396B3ACB"),
        ["pages-out-of-order"] = (PagesOutOfOrder, false, "82C990414D7432B9BE729D13480ABD45BF21B2FDEDECDAF783956E846CE71E37"),
        ["group-page-no-leaf"] = (GroupWithPageAndNoLeaf, false, "76F7C272FDF48EAF48913F10EDF50F2CBEF06F51A5AA78B99B2B177B14576D33"),
        ["mcid-ignores-children"] = (McidIgnoresChildren, false, "B5E938E5E1588152BDFFBB222D9B1AACF2D4C3F5D356C28C38CFF15E197E3B66"),
        ["signed-ua1"] = (Signed, true, "787296DBC0500F6DCFADA43D06B042DEDA124C12FCA21B0345373F19A6C477B5"),
    };

    public static TheoryData<string> Names => [.. Pins.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void ADocumentThatUsesNoContentKidMember_keepsItsBytes(string name)
    {
        var (build, sign, expected) = Pins[name];
        var d = build();
        var pdf = sign ? Sign(d) : Save(d);
        var actual = CatalogGoldenTests.NormalisedSha256(pdf);
        Assert.True(expected == actual, $"{name}: computed {actual}");
    }
}
