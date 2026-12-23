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
        ["text/own/Save"] = "6BBE21B501590664F89437D03B8459162371CF462D405B8A87ACBC21DB873A9C",
        ["text/own/PrepareForSigning"] = "3DD177562A19F8E61DAE7BFCCD61E55444089FEB47B3781B5D6628C063FD1B8C",
        ["text/own/Linearize"] = "3F93633053F334D9137D78F3DBDB91CACEF0C0799E3FC3B7DD880E6762CBB4F5",
        ["text/own/ObjectStreams"] = "6F6E1DBBB40AF2E329CBA7DC1F203BACA8DFC769B542553CA4EE90F41D688EAB",
        ["text/foreign/Save"] = "A12F6D52D6B546668891BB15C3DE370B9E666C19013305BD8D65256622AF94E9",
        ["text/foreign/PrepareForSigning"] = "7C8F9FAC365B7C0622361FD627656ED13D703B562F1A0B3B14A37ADFD6A60D7B",
        ["text/foreign/Linearize"] = "CE102329223E69A0F24AC038F0B882047562D77B5B8281F99668056A744DCB6E",
        ["text/foreign/ObjectStreams"] = "3CB90A6FED9702A6ACCF121D119F1DEFB69341C6CB9DB6B95F0DB95338B3CF43",
        ["check/own/Save"] = "D51716A1FB1406D01EDC8396E601E61993389A1FFA32D4216D02D0A1197BCE0F",
        ["check/own/PrepareForSigning"] = "06821AFCF9A7108238C9CFDEA1FAFB9A6D74FB37053E0061BEC0635700E57480",
        ["check/own/Linearize"] = "DB0B0589B73933447BF7175BD7F3E64CF1890FDBB9519A26A3B405A78A7486FB",
        ["check/own/ObjectStreams"] = "2A344C5BFEB1CDD20F8EFE8CDFC07B3CDF29AAF13CBE8256089D09CB73C6B208",
        ["check/foreign/Save"] = "D0D35F60A3F61C0BBFA6378323F82049A6FE8559E97AB7ED4FA710DDAC53E4EB",
        ["check/foreign/PrepareForSigning"] = "3ACBFF788CA738F82144C9F7A8FA34CF2638B809FFF1341A59C9F71874A2D3D1",
        ["check/foreign/Linearize"] = "38C7FEE1B9E2AA7DD7A41E247850180FBCE60F2F159F6812B3860D02A4387979",
        ["check/foreign/ObjectStreams"] = "61BC5484CC932168E9C39200D574FFDE0873A7AB145B92391076F8E7B0D7867B",
        ["choice/own/Save"] = "A1CDA6C469CA826638E119FC4D7BD1B6F3B89B4ABBF54999B1AA608E3E07F9B7",
        ["choice/own/PrepareForSigning"] = "0408AA35479F8CECBC732218793C739D07A73E18EA67C6CF58528ED92D5E0B99",
        ["choice/own/Linearize"] = "3F10B1097B5EB14BB6DA45B42CAE688BC0B3A4E2EA568C382673CC597DF519BC",
        ["choice/own/ObjectStreams"] = "EFF004A627813008F95D02FF920433BC0C3F1C0CFA9CC793CDD23784AAB47C5A",
        ["choice/foreign/Save"] = "142154ECAB8FE6B904C3DDB49FE4DA131C18A9CCA43700973717C855D31EA7D0",
        ["choice/foreign/PrepareForSigning"] = "739283EFDDBE890850C5A31AEA62CED34DC13B064F795129D596188387C01A0A",
        ["choice/foreign/Linearize"] = "200935C8C3D4C2E45643746BE8C3CFD6DD2CD152468CD5B99F13D8A41425C619",
        ["choice/foreign/ObjectStreams"] = "2C2896B44CAA7804BDE64AD64A4A652ACBF115EAC41ADAA7A9DD913EEF19FF96",
        ["button/own/Save"] = "6813CA43CA0F8819783DA9FDFF88E5E221A461CA2A009BB828119E96AA0A48B6",
        ["button/own/PrepareForSigning"] = "2BEF35F6956E9AAAAB855AA9F7ADBB689320637D38D315B9C6AD4505DD219681",
        ["button/own/Linearize"] = "EF2174962A9794CB4EEDF5C5FCF4486DFE810244EF5C444D161C0EEB52343118",
        ["button/own/ObjectStreams"] = "D0652EDD12EEE1F8C6C6DF890740BFB7032F71292F75F5FD6BC9EEC159E49A96",
        ["button/foreign/Save"] = "2E85D3A0156CFFDD24EE97E0D3E336CE1CC534CE9057C12B040AC06071021E31",
        ["button/foreign/PrepareForSigning"] = "9CB70F7AACAC86C9AD261BE74DE6A02FBB47BC98D2460E922E54E4F5F9045335",
        ["button/foreign/Linearize"] = "5EECD97DDD2AD69952712635EC62AE561AC27B6B7137623E92BAF4A5A1D11A40",
        ["button/foreign/ObjectStreams"] = "DB795B14F93B4F13C1D760E083EB8E62DF99313BA4025EDE1A8DAC8DAFCE5ABD",
        ["radioForeignFirst/own/Save"] = "2F85F53C3B5042B178997135F353477D6BDCB1898F82F4298668F4AA74A50243",
        ["radioForeignFirst/own/PrepareForSigning"] = "E167DCBAE076BDACC075BF38682958013A24EDA23162E7F24D64F352D28EDACD",
        ["radioForeignFirst/own/Linearize"] = "3C461BBD31F35444AEEEEC340DADB5F70C7AD6830834D634FDB65110190F4F7D",
        ["radioForeignFirst/own/ObjectStreams"] = "AC48B3F33ADDDBE31E58CA5E9619F8CCC8BC40EE68E7494E969E896467BCE2BC",
        ["radioForeignFirst/foreign/Save"] = "B6DF95F6FC93936B985DE3CE690D70B693D09331BDB47867DBC0BA9CEDEEE188",
        ["radioForeignFirst/foreign/PrepareForSigning"] = "FC54B7D12BB57271D6F4CF18B9668D2898C855417F0129A0F4EE557A18159FCC",
        ["radioForeignFirst/foreign/Linearize"] = "78EDB0EBC0E0190FB9600F8F1A352E07F49B1F06F5D2D2CAB2448B20CB2876B6",
        ["radioForeignFirst/foreign/ObjectStreams"] = "5A46534B5C53A2969C5CEF4B3520B4A0B4EA777A34FC28055F23665ADF85BA91",
        ["radioForeignLast/own/Save"] = "0912F1B755EE46FC80BA75EA4F05C14F85B1E985436D0A3EBD509B0F50D195A7",
        ["radioForeignLast/own/PrepareForSigning"] = "CBA58CAFB08C4A6C3F43C5A2F7FBC066529AE4F6E2B97FC2E70915BAEC6DB783",
        ["radioForeignLast/own/Linearize"] = "9DA7BD5ED57E1580FE16D783C7930A323F5D929216A3656E984A2E131B736D5B",
        ["radioForeignLast/own/ObjectStreams"] = "DC9B46C82E2BCC860BE5CD490AAE9262B563ADCFB113D082029CF523458C3266",
        ["radioForeignLast/foreign/Save"] = "37144BB1AD7CC848C4DB513C5B904E39AE22636920DC0FD3E1705CA906171864",
        ["radioForeignLast/foreign/PrepareForSigning"] = "1480E9133D93CC3ECD94A1462A00E192AFEEF0F08A077DF6DA275F9CFA00043F",
        ["radioForeignLast/foreign/Linearize"] = "09E35335AA5558AAE78E34CCD467ED30D5D35E15CB02270822CFA0EA448B44D9",
        ["radioForeignLast/foreign/ObjectStreams"] = "A85E8D5672EE948206D0BCFBDB757CD5052C1BBA868604EFB8C464E2F2B7BFDA",
        ["radioAllForeign/own/Save"] = "611174B7DD2F79EB07E465E644E65B87CBCC32115D5A04E28C26ED1DA769498C",
        ["radioAllForeign/own/PrepareForSigning"] = "77DCA4C41722D42CD14C272221DCF19B710908BC7BFFB3DC14956313F004B315",
        ["radioAllForeign/own/Linearize"] = "700B9E9BCF50658AD69B28DD8C5DECEF1A4EE8168775DA3C83B4D20CC48CBBB0",
        ["radioAllForeign/own/ObjectStreams"] = "DFCC0D0E07168EC576AAE2C10AAC73ECFD017EC31A36C9648C63461138100F77",
        ["radioAllForeign/foreign/Save"] = "C9F647686066FAE7A4F9A659F8595E5145B54F422128D0202A4B48CA62FA6BF2",
        ["radioAllForeign/foreign/PrepareForSigning"] = "9A927254B1E5C9496618DE4ED6293CF6A4B023554BAC00707C3091DC1B14746F",
        ["radioAllForeign/foreign/Linearize"] = "6C413447F59FE5E55AE328ED16413D3184CB93C6F0A2991DFF6C7557C0B81799",
        ["radioAllForeign/foreign/ObjectStreams"] = "DD17AC32E33E138EDBE170D58CC17A2770F095A71174F7257896F1FA09816BB4",
        ["leaf/own/Save"] = "2E83B3CD1E754D58CDCB29E0B2129241EBD3232366A867446F07C630DE4066EE",
        ["leaf/own/PrepareForSigning"] = "FE5ED5EED7D9B626CF5ABB2C0C79BA1C6C2AD18B41CA6C145BE9D9C71D91425A",
        ["leaf/own/Linearize"] = "A7BE55AB2435BE08A0104F4098CAF5CD9EBEB6C9B20F3B8ADC4A5339BC263D34",
        ["leaf/own/ObjectStreams"] = "0A37571CDF98A352E03B0C7E95E590F6599161EF878F9A838B64E3664EFAC168",
        ["group/own/Save"] = "E3133E22A57D386ED16E44BF5BA780A690BBF40CCFECEAF6C0A14DBED6912A11",
        ["group/own/PrepareForSigning"] = "634DC6E8B8AD4E8EE3EB89C3535877871A74894DEB1FCAD8E6514F83B1A13BB3",
        ["group/own/Linearize"] = "B265EB443118E37074468E2D512F87E8BDB84B585C500854BA4E64C004796A13",
        ["group/own/ObjectStreams"] = "264D9BB5AE55E58282382DC74B2768C1E9DFAB2C23827A28A7816A24F195A818",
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
