// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using VellumPdf.Document;
using VellumPdf.TestSupport.Matrix;
using Docs = VellumPdf.Kernel.Tests.ForeignPageDocuments;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A page that another document returned (#851). Saving the document that was given the page leaves the other document as it
/// was: its bytes equal those of a document that no call ever named.
/// </summary>
public sealed class ForeignPageTests
{
    // Recorded before the fix: what the saved document itself holds did not change.
    private static readonly Dictionary<string, string> Pins = new(StringComparer.Ordinal)
    {
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["text/own/Save"] = "FB69284C20503F9D82EE71CD206963896292EF815D98638080EE5707026DCCB2",
        ["text/own/PrepareForSigning"] = "3DAE0CF8E0E447F52900E0888C86DF84891F8A9A7D73E8D8E1C520992085F98F",
        ["text/own/Linearize"] = "07E6C7D313C44285AC29A9AB8DC76951C7C51D3C4DF135BC1BC063303AAAAE05",
        ["text/own/ObjectStreams"] = "951428992A276929C9C2BC4BC9FE302D44EC23C19CC233E6C46DC3278A7A1FC0",
        ["text/foreign/Save"] = "A9978C056BCD36ECF7AE779EAC7A3B8D135720CA8370A3D1DFC2E59A6E76F1BE",
        ["text/foreign/PrepareForSigning"] = "E12FB2702017805BA352E4BE72839813D57BE38E2B70551BB391106071C538BD",
        ["text/foreign/Linearize"] = "D2CF2E37949EEF90DC9DB107309C478094D805843D9E7FFE5140369147662A06",
        ["text/foreign/ObjectStreams"] = "4DB910B741C7E9C435AAB3CE2AC681DB16308ED35FD707C430B24FB5D83C8EDD",
        ["check/own/Save"] = "3AF62DEAA1F8F19D05DF7F740BDDD2A98ED15640B26A764801BCA782ABB3E386",
        ["check/own/PrepareForSigning"] = "2DAB38DE16AD4E757072FF5C87FCF3C32A269E3E4AE09548A85D24EA86AE8402",
        ["check/own/Linearize"] = "387ED1B30665EDDFA408C41406B0245C01E8AE6B746062AE23907BC9DBBB4EAA",
        ["check/own/ObjectStreams"] = "7E9C57485AC1EC2398F117653702E9B37DD85AF5D760AEA94B2064E77AE00705",
        ["check/foreign/Save"] = "01F486B69C4969F20A27B0C301C59A4C1A1CBE3CAC95F8A74491644E09F607F3",
        ["check/foreign/PrepareForSigning"] = "2128D9F5245F2ADF005BAC17D363BF6266052A82311E405B5A431B39705CF7D1",
        ["check/foreign/Linearize"] = "76967B677CF41675C72A16625CE13DDB417B4A2E9E84A6C973DFEC7751419E77",
        ["check/foreign/ObjectStreams"] = "9CA0CBA0C800869E66445ED4DE204218EFC8DAFD7D2B2FB7EA44FA2B100ACCE2",
        ["choice/own/Save"] = "F16D7AFCC029A19FBD93EE45299C458DEB8CCAF58D4AB229FA0FCC9191483875",
        ["choice/own/PrepareForSigning"] = "0AF8ABE5B0196D8E065C145F59315C1E792380B9E1F8586CE3F740A07543CA0F",
        ["choice/own/Linearize"] = "3846E775980372A2A1002F0F5CF3EC0E06BDDBE4734C62E06221BD4F63CE1DDF",
        ["choice/own/ObjectStreams"] = "881100732777E92FF61719CEBB07E230FECD19E5A43B970DF8DA1B563D359570",
        ["choice/foreign/Save"] = "65785B944BDBB0FB090A040D42774A6B92832A287A4E647FBD0BBAD5439DCC92",
        ["choice/foreign/PrepareForSigning"] = "0B1230CCC70016E7D1E56D8170378A2B58E2950133B5087DB2474CD93971D558",
        ["choice/foreign/Linearize"] = "4954D2555FA66FE75E309D869DD84D198B4356B094C62CFE60886357D551FB47",
        ["choice/foreign/ObjectStreams"] = "40F383388CDDDB1E0FEB26CDBCC72819DEDDA1511149FAB72A4310FA78BA0C97",
        ["button/own/Save"] = "298EFE9C35924FF030A5450B1242D36780536665F500F81BCC9C6A676915F3B3",
        ["button/own/PrepareForSigning"] = "D5F157D3389ABF0A93FCB57F9EA357EA77CC0A74E571EE864005C90D050AE355",
        ["button/own/Linearize"] = "D4F58310B8BFE994A22D29C7CB8AD64D33525D04EFA52AB4311D45A2DC16A855",
        ["button/own/ObjectStreams"] = "C68167A9544EC17AB4EE23AB982B452793CA9F8BE466C759EA94143ACA9E34C8",
        ["button/foreign/Save"] = "1EDCDA4C7FDAC0A2B284FA30D7466A7660E6454026BDB7F59B980C5E174139CC",
        ["button/foreign/PrepareForSigning"] = "F694C033D912A3AAACD6BE66EA05605BB8A0A92B41546D1276F4EF55F7BDE9F2",
        ["button/foreign/Linearize"] = "95CEDBD067F8235E61E761D0C7A785F9BD0622ECA18BE24ED9675C2E0BDA724D",
        ["button/foreign/ObjectStreams"] = "A3FAF00DBE5E4C0C3D4F460650B13DFC42950AED4F714A62C9FE409EC095119A",
        ["radioForeignFirst/own/Save"] = "15800446DB23A88885B3725644F759BA6554C22E81FC91BDC1CD812B9D7FDBFB",
        ["radioForeignFirst/own/PrepareForSigning"] = "3D0CEF181572C36C63FCDD0CDC6F4492AE296A380ED54524BD6C7B8428E1ED7F",
        ["radioForeignFirst/own/Linearize"] = "53A8AE6514B7C75F05C45503ABDF217381AF5E2AE643C79FA3F196E43117ACE4",
        ["radioForeignFirst/own/ObjectStreams"] = "7440457343AAA21CF57FBBB3DDFD593CEC0258ABC7D64A87DA6373023ADCBD52",
        ["radioForeignFirst/foreign/Save"] = "5D782E0C3EBF7C1432792FA9538DF6B588C042839DC69ADF6756937914AAE380",
        ["radioForeignFirst/foreign/PrepareForSigning"] = "575CBE8D0AF7C4731FADAFF3D40EA0264FB97C43135D24F338A46B06191DD7DB",
        ["radioForeignFirst/foreign/Linearize"] = "BF830CC028E02C5428B20138615D2EF270A6F48256CB713309751B1B5D489018",
        ["radioForeignFirst/foreign/ObjectStreams"] = "B3CCC7B39A6521D991F274085E5DBA9DFDFBF1449B5918A6A687AA9B0E493643",
        ["radioForeignLast/own/Save"] = "A7679C43DE66454D9C45AABF09E8E8C81E54C9324D5BEB09C921235951370D58",
        ["radioForeignLast/own/PrepareForSigning"] = "36C3004D23DAD2FA189747D031D41BCC500B61F971A6015722ED3833F9A88256",
        ["radioForeignLast/own/Linearize"] = "23AE5872EB19605E6A166853ABDC959C5CCBE46A2AEAC85A015F5A325231742B",
        ["radioForeignLast/own/ObjectStreams"] = "32B47E309E370EFED93F779349B5E460B0FC09406811EB619501C622C42931D1",
        ["radioForeignLast/foreign/Save"] = "D2FF43FBF03E69757C5F720A0596F5B1F7BA15837D7333578274BA9C866E3232",
        ["radioForeignLast/foreign/PrepareForSigning"] = "FF550F0F907C19D2A6C6B174EA366FEED5AC5997C2DC3F43D29CDAB5F170B41B",
        ["radioForeignLast/foreign/Linearize"] = "F3BC78BAB2CCE90967987CAAEE503CBCD75883AD79420B7D30B7FF8F4FB4AF35",
        ["radioForeignLast/foreign/ObjectStreams"] = "33F640EF2F2484283ACD2D6F9C35CA092D1094E5FB6DE909722B5931E20B6C8F",
        ["radioAllForeign/own/Save"] = "0BA9EE46F2A53D3A37AFE8839DEBAF7AB883A4DF2F9B4653E77B08364466C0B7",
        ["radioAllForeign/own/PrepareForSigning"] = "A110A5CBE234548D81532EDDC2943D7B05B4BF06B1ED7C961EB2136862ECEB1D",
        ["radioAllForeign/own/Linearize"] = "5DECF5ACFEA509164C8546EC2E944127DC0788BBA6F2B94D34E0E409B2ABDB1C",
        ["radioAllForeign/own/ObjectStreams"] = "C728F1A73419AE30791D0198BEEC83114DA639B5379190090B0FE7DD56C3747D",
        ["radioAllForeign/foreign/Save"] = "239E7A900E3249527565C33E23F26954E9D985E991AA413E44ADB4B8925731C4",
        ["radioAllForeign/foreign/PrepareForSigning"] = "902BF77AF8045FD501BD7FA3580D634EB36500550DC14F2A2A912B7E28219D92",
        ["radioAllForeign/foreign/Linearize"] = "CC977A8ED030C57A1D77B2AE961C01910B64195536C1B135FCAE13FA8F2373E8",
        ["radioAllForeign/foreign/ObjectStreams"] = "1C180CBBD98664DC0AB4C3D570F63DCE57E71AE9A56C6251F0C03525AE18E750",
        ["leaf/own/Save"] = "BAEEEA8212C045BE27A107A147E31E7E6849541F9E0A00BA5A8D1F0353CFA566",
        ["leaf/own/PrepareForSigning"] = "58D150F1918E09759F8F895E90D8A4954A73E73A33CC4D7DB7A1470FCD62CF9D",
        ["leaf/own/Linearize"] = "852CDC9E6F8358BD2CE52AF43856942E886626E0733C8EA42DE6227693E4C133",
        ["leaf/own/ObjectStreams"] = "B8598B2725A3E9F582479B94BEFB80B142DE8269E5C55EBE7E8DBE8C941A270D",
        ["group/own/Save"] = "4CEDECE7B19D9F14BF0A01A94D7A2CA23EEF69CDDE63165B5129690C2F9732F1",
        ["group/own/PrepareForSigning"] = "85313190B150D9EE3D58CEA5A2084AA3D87E862B76D0B7FD579F19F0A5A1D98A",
        ["group/own/Linearize"] = "7AB8ED3A549E88C11B0D2B207A7298D7BDAFC0EAC34611B4CCF3449CC3449331",
        ["group/own/ObjectStreams"] = "F09147416206A0DDCABF020743692E54FE9193056FDE94564D3487BB6CE48360",
    };

    private static byte[] Untouched(PdfConformance claim = PdfConformance.None, bool tagged = false) =>
        Docs.Write(Docs.Lender(claim, tagged).Document);

    // ── Form fields ──────────────────────────────────────────────────────────────────────

    public static TheoryData<PdfConformance, SaveCall, SaveSettings> Cells() => SaveMatrix.KernelCells();

    [Theory]
    [MemberData(nameof(Cells))]
    public async Task FieldsOnAnotherDocumentsPageLeaveThatDocumentUnchanged(
        PdfConformance claim, SaveCall call, SaveSettings settings)
    {
        var lenders = new List<PdfDocument>();
        await SaveMatrix.RunKernel(
            c =>
            {
                var d = Docs.New(c);
                var own = d.AddPage();
                var (lender, page) = Docs.Lender(c);
                lenders.Add(lender);
                foreach (var kind in Docs.FieldKinds)
                    Docs.AddField(d, kind, own, page);
                // The two buttons on the document's own page, which PDF/UA-1 asks to be tagged (#777).
                return FormTagging.ForUa1(d, ("radioForeignFirst", "2"), ("radioForeignLast", "1"));
            },
            claim,
            call,
            settings,
            outcome =>
            {
                if (outcome.Refusal is null)
                    Assert.NotEmpty(outcome.Bytes);
            });

        var expected = Untouched(claim);
        Assert.NotEmpty(lenders);
        Assert.All(lenders, lender => Assert.Equal(expected, Docs.Write(lender)));
    }

    public static TheoryData<string, PdfConformance, string, bool> KindCells()
    {
        var data = new TheoryData<string, PdfConformance, string, bool>();
        foreach (var kind in Docs.FieldKinds)
            foreach (var claim in SaveMatrix.Claims)
                foreach (var path in Docs.Paths)
                {
                    data.Add(kind, claim, path, false);
                    data.Add(kind, claim, path, true);
                }

        return data;
    }

    [Theory]
    [MemberData(nameof(KindCells))]
    public void EachFieldKindLeavesTheLenderUnchanged(string kind, PdfConformance claim, string path, bool lenderSavedFirst)
    {
        var d = Docs.New(claim);
        var own = d.AddPage();
        var (lender, page) = Docs.Lender(claim);
        Docs.AddField(d, kind, own, page);
        // A group with a button on the document's own page needs it tagged under PDF/UA-1 (#777).
        if (kind is "radioForeignFirst" or "radioForeignLast")
            FormTagging.ForUa1(d, (kind, kind == "radioForeignFirst" ? "2" : "1"));

        var first = lenderSavedFirst ? Docs.Write(lender) : null;
        Docs.Write(d, path);

        Assert.Equal(Untouched(claim), first ?? Docs.Write(lender));
    }

    public static TheoryData<string, string, string> PinCells()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var kind in Docs.FieldKinds)
            foreach (var where in new[] { "own", "foreign", "detached" })
                foreach (var path in Docs.Paths)
                    data.Add(kind, where, path);
        return data;
    }

    [Theory]
    [MemberData(nameof(PinCells))]
    public void TheSavedDocumentKeepsItsBytes(string kind, string where, string path)
    {
        // A detached page and another document's page give the same file, and SaveAsync writes what Save writes.
        var key = $"{kind}/{(where == "own" ? "own" : "foreign")}/{(path == "SaveAsync" ? "Save" : path)}";

        var bytes = Docs.Write(Docs.WithField(kind, where), path);

        Assert.Equal(Pins[key], CatalogGoldenTests.NormalisedSha256(bytes));
    }

    [Theory]
    [InlineData("leaf")]
    [InlineData("group")]
    public void AnElementOnAnOwnPageKeepsItsBytes(string kind)
    {
        foreach (var path in Docs.Paths)
        {
            var bytes = Docs.Write(Docs.WithOwnElement(kind), path);

            Assert.Equal(Pins[$"{kind}/own/{(path == "SaveAsync" ? "Save" : path)}"], CatalogGoldenTests.NormalisedSha256(bytes));
        }
    }

    // ── Structure elements ───────────────────────────────────────────────────────────────

    private static PdfPage Elsewhere(string where, PdfDocument lender) =>
        where == "foreign" ? lender.Pages[0] : new PdfPage(PageSize.A4);

    public static TheoryData<string, string, PdfConformance> LeafCells()
    {
        var data = new TheoryData<string, string, PdfConformance>();
        foreach (var where in new[] { "foreign", "detached" })
            foreach (var shape in new[] { "root", "underGroup", "withChild" })
                foreach (var claim in SaveMatrix.Claims)
                    data.Add(where, shape, claim);
        return data;
    }

    [Theory]
    [MemberData(nameof(LeafCells))]
    public void ALeafOnAPageTheDocumentDoesNotHoldIsRefusedBeforeAnythingIsWritten(
        string where, string shape, PdfConformance claim)
    {
        foreach (var path in Docs.Paths)
        {
            var d = Docs.New(claim, tagged: true);
            var own = d.AddPage();
            var (lender, _) = Docs.Lender(claim, tagged: true);
            var leaf = new PdfStructElem("P") { Page = Elsewhere(where, lender), Mcid = 0 };
            if (shape == "withChild")
                leaf.AddChild(new PdfStructElem("Span"));
            if (shape == "underGroup")
            {
                var group = new PdfStructElem("Sect");
                group.AddChild(leaf);
                d.RegisterStructElem(group);
            }
            else
            {
                d.RegisterStructElem(leaf);
            }

            var destination = new MemoryStream();
            var ex = Assert.Throws<InvalidOperationException>(() => Docs.Write(d, path, destination));

            Assert.Equal(LeafMessage("P", "", where), ex.Message);
            Assert.Equal(0, destination.Length);
            Assert.Equal(Untouched(claim, tagged: true), Docs.Write(lender));

            // The refused call leaves the document usable.
            leaf.Page = own;
            Assert.NotEmpty(Docs.Write(d, path));
        }
    }

    private static string LeafMessage(string type, string alt, string where, int mcid = 0) =>
        $"The {type} structure element with Mcid {mcid}{alt} has a Page that belongs to " +
        (where == "foreign" ? "another document" : "no document") +
        ". An Mcid numbers marked content on a page, and the file names that page in the element's /Pg entry " +
        "(ISO 32000-2, 14.7.5.2; ISO 32000-1, 14.7.4.2). The page is not in this document's file, so the element could not " +
        "name it and the file would not comply. Set its Page to a page that this document's AddPage returned, or set its Mcid " +
        "to -1 if it has no marked content. Nothing was written, and the document is unchanged: fix it and save again; a Layout Document has to be built again.";

    [Theory]
    [InlineData("foreign", "A chart", "A chart")]
    [InlineData("detached", "0123456789012345678901234567890123456789 and more", "0123456789012345678901234567890123456789...")]
    [InlineData("detached", "012345678901234567890123456789012345678\U0001F600 and more", "012345678901234567890123456789012345678...")]
    public void TheRefusalNamesTheElementByItsAltTextCutAfterFortyCharacters(string where, string alt, string shown)
    {
        var d = Docs.New(PdfConformance.None, tagged: true);
        d.AddPage();
        var (lender, _) = Docs.Lender(PdfConformance.None, tagged: true);
        d.RegisterStructElem(new PdfStructElem("Figure") { Page = Elsewhere(where, lender), Mcid = 0, AltText = alt });

        var ex = Assert.Throws<InvalidOperationException>(() => d.Save(new MemoryStream()));

        Assert.Equal(LeafMessage("Figure", $" (AltText '{shown}')", where), ex.Message);
    }

    // The second leaf, after one the save accepts, with another Mcid and an empty AltText.
    [Fact]
    public void ALaterLeafIsRefusedWithItsOwnMcidAndAnEmptyAltTextIsNotShown()
    {
        var d = Docs.New(PdfConformance.None, tagged: true);
        var own = d.AddPage();
        var (lender, _) = Docs.Lender(PdfConformance.None, tagged: true);
        d.RegisterStructElem(new PdfStructElem("P") { Page = own, Mcid = 0 });
        d.RegisterStructElem(new PdfStructElem("Figure") { Page = Elsewhere("foreign", lender), Mcid = 7, AltText = "" });

        var ex = Assert.Throws<InvalidOperationException>(() => d.Save(new MemoryStream()));

        Assert.Equal(LeafMessage("Figure", "", "foreign", 7), ex.Message);
    }

    [Fact]
    public void AnElementWithNoMarkedContentOnAnotherDocumentsPageIsSaved()
    {
        var d = Docs.New(PdfConformance.None, tagged: true);
        d.AddPage();
        var (lender, _) = Docs.Lender(PdfConformance.None, tagged: true);
        d.RegisterStructElem(new PdfStructElem("P") { Page = Elsewhere("foreign", lender), Mcid = -1 });

        using var destination = new MemoryStream();
        d.Save(destination);

        Assert.NotEqual(0, destination.Length);
    }

    public static TheoryData<string, PdfConformance> GroupCells()
    {
        var data = new TheoryData<string, PdfConformance>();
        foreach (var where in new[] { "foreign", "detached" })
            foreach (var claim in SaveMatrix.Claims)
                data.Add(where, claim);
        return data;
    }

    [Theory]
    [MemberData(nameof(GroupCells))]
    public void AGroupingElementsForeignPageGetsNoParentTreeKey(string where, PdfConformance claim)
    {
        foreach (var path in Docs.Paths)
        {
            var (lender, _) = Docs.Lender(claim, tagged: true);

            byte[] Build(PdfPage? groupPage)
            {
                var d = Docs.New(claim, tagged: true);
                var own = d.AddPage();
                d.RegisterStructElem(new PdfStructElem("Sect") { Page = groupPage });
                d.RegisterStructElem(new PdfStructElem("P") { Page = own, Mcid = 0 });
                return Docs.Write(d, path);
            }

            var bytes = Build(Elsewhere(where, lender));

            Assert.Equal(
                CatalogGoldenTests.NormalisedSha256(Build(null)),
                CatalogGoldenTests.NormalisedSha256(bytes));
            Assert.Equal(Untouched(claim, tagged: true), Docs.Write(lender));
        }
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("detached")]
    public void AGroupingElementWithContentOnAnOwnPageKeysThatPageOnly(string where)
    {
        var (lender, _) = Docs.Lender(tagged: true);
        var d = Docs.New(tagged: true);
        var own = d.AddPage();
        var group = new PdfStructElem("P") { Page = Elsewhere(where, lender) };
        group.AddMarkedContent(own, 0);
        d.RegisterStructElem(group);

        var text = Encoding.Latin1.GetString(Docs.Write(d));

        Assert.Single(Regex.Matches(text, @"/Nums \[0 \d+ 0 R\]"));
        Assert.Contains("/ParentTreeNextKey 1\n", text, StringComparison.Ordinal);
        Assert.Contains("/StructParents 0", text, StringComparison.Ordinal);
        Assert.Equal(Untouched(tagged: true), Docs.Write(lender));
    }

    [Theory]
    [InlineData("foreign", "P", 0)]
    [InlineData("foreign", "Sect", -1)]
    [InlineData("detached", "P", 0)]
    [InlineData("detached", "Sect", -1)]
    public void AnUntaggedDocumentIgnoresTheElementAndLeavesTheLenderUnchanged(string where, string type, int mcid)
    {
        foreach (var path in Docs.Paths)
        {
            var (lender, _) = Docs.Lender();

            byte[] Build(bool withElement)
            {
                var d = Docs.New();
                d.AddPage();
                if (withElement)
                    d.RegisterStructElem(new PdfStructElem(type) { Page = Elsewhere(where, lender), Mcid = mcid });
                return Docs.Write(d, path);
            }

            Assert.Equal(
                CatalogGoldenTests.NormalisedSha256(Build(false)),
                CatalogGoldenTests.NormalisedSha256(Build(true)));
            Assert.Equal(Untouched(), Docs.Write(lender));
        }
    }
}
