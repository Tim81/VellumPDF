// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Document;
using VellumPdf.Forms;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A form document that is valid today keeps its bytes while the Add field methods gain refusals
/// (#772, #775, #783) and the radio flag changes (#773). The population is every Add kind with and
/// without a value, a radio group with a selection, and a choice field with a valid selection or with
/// options and none, under a fixed <see cref="PdfDocument.Timestamp"/> and
/// <see cref="PdfDocument.DocumentId"/>. Each cell is recorded below as a SHA-256, of the saved file or,
/// for a cell under a claim, of the normalised file (<c>CatalogGoldenTests.NormalisedSha256</c>). They were
/// first taken on commit c99ee72c, before any of the four changes. They were re-recorded after the XMP
/// packet header fix (#742), which shortens each file by 3 bytes and shifts the offsets after it. A radio
/// group with no selection and a choice field with neither options nor selection are not in the population: their bytes
/// change on purpose (#773, #775). The cells that hold every drawn character were
/// recorded on d85c4874, before #774 and #782. The cells for positive sizes, zero-area rectangles, a radio size at or
/// below zero and the conformance claims were recorded on 641485a9, before #780 and #781. The cells for a push
/// button under PDF/A were recorded with #776, which changed its appearance dictionary.
/// Every cell with a claim was recorded again with #671, which draws the button marks under a claim as
/// paths and leaves ZapfDingbats out of the form. The four cells for what #671 leaves unchanged without
/// a claim were recorded on ece575ec, before it.
/// The cells with a claim were recorded once more when they took a form font, which their text is
/// drawn with and which is written into the file.
/// </summary>
public sealed class FormFieldByteIdentityTests
{
    private static readonly DateTimeOffset Pinned = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    private static PdfRectangle Box(double y) => new(72, y, 272, y + 20);

    private static readonly FormFieldOptions Flags = new() { ReadOnly = true, Required = true, Multiline = true, FontSize = 9 };

    // Every character the appearance draws as its own WinAnsiEncoding byte: none is a line break
    // or one of the control codes drawn as a space (#774, #782).
    private static readonly string Drawn = new(
    [
        .. Enumerable.Range(0x20, 0x5F).Select(i => (char)i),
        .. Enumerable.Range(0xA0, 0x60).Select(i => (char)i),
        .. "€‚ƒ„…†‡ˆ‰Š‹ŒŽ‘’“”•–—˜™š›œžŸ",
    ]);

    private static readonly Dictionary<string, Action<PdfDocument, PdfPage, PdfPage>> Cells = new(StringComparer.Ordinal)
    {
        ["text-default"] = (d, p, _) => d.AddTextField(p, "t", Box(700)),
        ["text-value"] = (d, p, _) => d.AddTextField(p, "t", Box(700), "hello"),
        ["text-value-flags"] = (d, p, _) => d.AddTextField(p, "t", Box(700), "hello", Flags),
        ["text-name-chars"] = (d, p, _) => d.AddTextField(p, "a b-c_dé", Box(700), "v"),
        ["check-off"] = (d, p, _) => d.AddCheckBox(p, "c", Box(700)),
        ["check-on"] = (d, p, _) => d.AddCheckBox(p, "c", Box(700), true),
        ["check-on-flags"] = (d, p, _) => d.AddCheckBox(p, "c", Box(700), true, Flags),
        ["push"] = (d, p, _) => d.AddPushButton(p, "b", Box(700), "Go"),
        ["push-flags"] = (d, p, _) => d.AddPushButton(p, "b", Box(700), "Go", Flags),
        ["choice-combo-no-selection"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["x", "y", "z"]),
        ["choice-list-no-selection"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["x", "y", "z"], null, false),
        ["choice-combo-first"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["x", "y", "z"], "x"),
        ["choice-combo-middle"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["x", "y", "z"], "y"),
        ["choice-list-last"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["x", "y", "z"], "z", false),
        ["choice-one-option-flags"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["only"], "only", true, Flags),
        ["choice-text-options"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), ["a b", "é", ""], "é"),
        ["radio-first"] = (d, p, _) => d.AddRadioButtonGroup("rg", Radios(p, p), "A"),
        ["radio-middle"] = (d, p, _) => d.AddRadioButtonGroup("rg", Radios(p, p), "B"),
        ["radio-last-flags"] = (d, p, _) => d.AddRadioButtonGroup("rg", Radios(p, p), "C", Flags),
        ["radio-two-pages"] = (d, p, q) => d.AddRadioButtonGroup("rg", Radios(p, q), "C"),
        ["radio-one-button"] = (d, p, _) => d.AddRadioButtonGroup("rg", [new RadioOption(p, Box(700), "Only")], "Only"),
        ["text-drawn-characters"] = (d, p, _) => d.AddTextField(p, "t", Box(700), Drawn),
        ["text-drawn-characters-flags"] = (d, p, _) => d.AddTextField(p, "t", Box(700), Drawn, Flags),
        ["choice-drawn-characters"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), [Drawn, "x"], Drawn),
        ["push-drawn-characters"] = (d, p, _) => d.AddPushButton(p, "b", Box(700), Drawn),
        ["radio-latin1-export"] = (d, p, _) => d.AddRadioButtonGroup("rg", [new RadioOption(p, Box(600), "café (1)")], "café (1)"),
        ["all-kinds"] = (d, p, q) =>
        {
            d.AddTextField(p, "t", Box(700), "hello");
            d.AddCheckBox(p, "c", Box(660), true);
            d.AddChoiceField(q, "ch", Box(700), ["x", "y"], "y");
            d.AddRadioButtonGroup("rg", Radios(p, q), "B");
            d.AddPushButton(q, "b", Box(500), "Go");
        },
        ["all-kinds-size-4"] = (d, p, _) => AllKinds(d, p, new() { FontSize = 4 }),
        ["all-kinds-size-written-0.001"] = (d, p, _) => AllKinds(d, p, new() { FontSize = 0.001 }),
        ["all-kinds-multiline"] = (d, p, _) => AllKinds(d, p, new() { Multiline = true }),
        ["zero-width"] = (d, p, _) => AllKinds(d, p, new(), ZeroWidth),
        ["zero-width-size-0"] = (d, p, _) => AllKinds(d, p, new() { FontSize = 0 }, ZeroWidth),
        ["zero-height"] = (d, p, _) => AllKinds(d, p, new(), ZeroHeight),
        ["zero-height-size-0"] = (d, p, _) => AllKinds(d, p, new() { FontSize = 0 }, ZeroHeight),
        ["radio-size-0"] = (d, p, _) => d.AddRadioButtonGroup("rg", Radios(p, p), "A", new() { FontSize = 0 }),
        ["radio-size-minus-12"] = (d, p, _) =>
            d.AddRadioButtonGroup("rg", Radios(p, p), "A", new() { FontSize = -12 }),
        // Without a claim the marks stay ZapfDingbats characters and an empty appearance keeps its
        // font (#671). Recorded on ece575ec, before that change.
        ["check-on-size-24"] = (d, p, _) => d.AddCheckBox(p, "c", Box(700), true, new() { FontSize = 24 }),
        ["radio-size-30"] = (d, p, _) => d.AddRadioButtonGroup("rg", Radios(p, p), "A", new() { FontSize = 30 }),
        ["push-empty-caption"] = (d, p, _) => d.AddPushButton(p, "b", Box(700), ""),
        ["choice-no-options"] = (d, p, _) => d.AddChoiceField(p, "ch", Box(700), []),
        ["ua1-tagged-alt"] = (d, p, _) =>
        {
            Claimed(d, p, PdfConformance.PdfUA1);
            foreach (var (name, export) in new (string, string?)[] { ("t", null), ("c", null), ("combo", null), ("list", null), ("rg", "A"), ("b", null) })
            {
                var form = new PdfStructElem("Form") { AltText = name };
                if (export is null)
                    form.AddFormFieldReference(name);
                else
                    form.AddFormFieldReference(name, export);
                d.RegisterStructElem(form);
            }
        },
        ["a2b-all-but-push"] = (d, p, _) => Claimed(d, p, PdfConformance.PdfA2b),
        ["a2u-all-but-push"] = (d, p, _) => Claimed(d, p, PdfConformance.PdfA2u),
        ["a2a-all-but-push"] = (d, p, _) => Claimed(d, p, PdfConformance.PdfA2a),
        ["a2b-push-flags"] = (d, p, _) => ClaimedPush(d, p, PdfConformance.PdfA2b),
        ["a2u-push-flags"] = (d, p, _) => ClaimedPush(d, p, PdfConformance.PdfA2u),
        ["a2a-push-flags"] = (d, p, _) => ClaimedPush(d, p, PdfConformance.PdfA2a),
    };

    private static PdfRectangle ZeroWidth(double y) => new(72, y, 72, y + 20);

    private static PdfRectangle ZeroHeight(double y) => new(72, y, 272, y);

    private static void AllKinds(
        PdfDocument d,
        PdfPage p,
        FormFieldOptions options,
        Func<double, PdfRectangle>? box = null,
        bool push = true)
    {
        box ??= Box;
        d.AddTextField(p, "t", box(700), "hello", options);
        d.AddCheckBox(p, "c", box(660), true, options);
        d.AddChoiceField(p, "combo", box(620), ["x", "y"], "y", true, options);
        d.AddChoiceField(p, "list", box(580), ["x", "y"], "y", false, options);
        d.AddRadioButtonGroup("rg", [new RadioOption(p, box(540), "A")], "A", options);
        if (push)
            d.AddPushButton(p, "b", box(500), "Go", options);
    }

    // Under PDF/A the push button has cells of its own, with options.
    private static void Claimed(PdfDocument d, PdfPage p, PdfConformance claim)
    {
        Declare(d, claim);
        AllKinds(d, p, new(), push: claim == PdfConformance.PdfUA1);
    }

    private static void ClaimedPush(PdfDocument d, PdfPage p, PdfConformance claim)
    {
        Declare(d, claim);
        d.AddPushButton(p, "b", Box(700), "Go", Flags);
    }

    private static void Declare(PdfDocument d, PdfConformance claim)
    {
        d.Conformance = claim;
        d.Language = "en-US";
        d.Info.Title = "Form";
        d.SetFormFont(TestFormFont.Bytes);
        if (claim != PdfConformance.PdfUA1)
            d.SetPdfAOutputIntent(IccProfiles.Srgb, 3, "sRGB");
    }

    private static RadioOption[] Radios(PdfPage first, PdfPage second) =>
    [
        new RadioOption(first, Box(600), "A"),
        new RadioOption(first, Box(560), "B"),
        new RadioOption(second, Box(520), "C"),
    ];

    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["all-kinds"] = "440F7CBB236689B3B97053AF5EF0B04FB2A8CA2EDA169B8D03274EECEE63729A",
        ["check-off"] = "079E98930DB2936D35D21C2568110D0B1394A27C079A18FB5474EB0539F889C6",
        ["check-on"] = "3F68E9D2FA206AC8FE50F31D1264F4D828E9B0B554CA2C23F1BBCA62E423FE49",
        ["check-on-flags"] = "9888366241DF85EE54988764BA9AED57FF27C9324259A70A996F48D79D144553",
        ["choice-drawn-characters"] = "005CAECC4DBE29924DAA3E737234ADD5ACBD0CAD82E67236800DC22977332901",
        ["choice-combo-first"] = "79DE2C32CED2692EC1762C3E8142E526B2E22DC82477365ADC70D0F6B5EBB872",
        ["choice-combo-middle"] = "390FEA54AD05238F7E43565E929A3A74A556D69583E0B93FE3B9797985DFAF86",
        ["choice-combo-no-selection"] = "79DE2C32CED2692EC1762C3E8142E526B2E22DC82477365ADC70D0F6B5EBB872",
        ["choice-list-last"] = "D489D6034A0C18E874186D37A964CA1864ED32A3D98AA9E558569059D9541D91",
        ["choice-list-no-selection"] = "758EFB1BEFD9B7D0169CC84D671A01E5A1BDF896DE89FD7E2C284A3EFEF6571A",
        ["choice-one-option-flags"] = "821F696B66A845165542DE72878F53381D1D2D4660A161329266AFEEFE5A05F9",
        ["choice-text-options"] = "EC0812F97333A485ABDE9F3A81DF1AFF97B7622D560667D0B6E571C04C5CD9EB",
        ["push"] = "71AF0724555C3B34BE3EB8CC93E4E28B8ECBADEB679E5CEE4D21621299E43CD2",
        ["push-drawn-characters"] = "462591F5F050B4B5E00F9ACE6DB5765857E8B72688EC9ABA92F0A90344829FC7",
        ["push-flags"] = "B90214311877280F994BBD8DCB7094DD9AEC338C9F50E4E88C6BFDA236E67EE8",
        ["radio-first"] = "93B736005DC7C274AA80F939AEFE65BC86A9BD1767F5C32A99105F58875B95B5",
        ["radio-latin1-export"] = "A0516073BB4BB4D8A91FAD12D2645198592BD0F8DFF33F091536DB0C36F926C7",
        ["radio-last-flags"] = "139DA504B0C1E9EB99C5E6B55A2AC54CD83C2FC848CF1DB4CD91F6DE5CD38337",
        ["radio-middle"] = "D0B01DCABFC7CBF7F3A9B09DBEA9720E36BDC7565F2B5E75A7BA14551AD4F5AC",
        ["radio-one-button"] = "A50F08807379B7CF6FFA12F87CD5C43D2C21E4E3232F41F24E2FF2EA79A0B1ED",
        ["radio-two-pages"] = "F0FCC943FA623CC9F65031406BF1069F1AFD11364E89C35DD390C0F12D7FE1C3",
        ["text-default"] = "6AAE6309BB51FBF2FDAF409DADD76FDC75CD3223EFE5AD3F9FB0F75CABC370FA",
        ["text-drawn-characters"] = "77D670DEF46846A28BF6F10C9E0BBF4B46684D742CF234F3E1581C468C3D26FA",
        ["text-drawn-characters-flags"] = "C1A17BEF60D74C446500F26B9567C0FCD417096BAFA5BDA08D9A49114B3E56E7",
        ["text-name-chars"] = "780C59BEA1F83764B8FD3D25416E2E658823908BB6CB42508F01EFC9F30AF1F9",
        ["text-value"] = "DA0B9AD85DB5525DE976BD84185BF838C5BAACDAAAF26A012435AF7A56E0DCA7",
        ["text-value-flags"] = "C22FADED1E7BE902980550F5C0996C1EAE68A2A8C18B86086198D370D62231FD",
        ["all-kinds-size-4"] = "7FAA4B7E8983FAC77ACA6C040AB7612F66AF410B20C44B60F2E28311B6DC1B7F",
        ["all-kinds-size-written-0.001"] = "178801BF0645F26EDCDAB3E0A3A4102F226CEB326031BB1E2270F5F252A89F11",
        ["all-kinds-multiline"] = "22D0567F3070BD00ADE72AD91C0E934AA726B79273C6720FECBFD683AA9505B4",
        ["zero-width"] = "50637B23BCEEA6E7E4ED05DB793071D90F285B8ADD3F530910FEB05BC36169FF",
        ["zero-width-size-0"] = "3741C607466DE45BD5992E40895231904E715BD3512D875EEB5CC0CF388F0D4E",
        ["zero-height"] = "CCE90575E498069155D2645F5A99D9D6F0E56391EE296F74CCD63D5078E28111",
        ["zero-height-size-0"] = "F9022121F1B71929AE5311207ACEC26F33C4BE04BB78878DBBE68C75C1D41246",
        ["radio-size-0"] = "A83E9D1EF8880E903F1292265996FA84DC613BFF07E523BDD55C75ACDF28721B",
        ["radio-size-minus-12"] = "A83E9D1EF8880E903F1292265996FA84DC613BFF07E523BDD55C75ACDF28721B",
        ["ua1-tagged-alt"] = "FE9811E3EB57DFCA344A0E8A2AE580C2191B83B3B69DC8486B3AC9154892A965",
        ["a2b-all-but-push"] = "8671CAAAF3280B4EB27B7C4474084E60C7B164EBD9F3B6C35D7047157FAD302A",
        ["a2u-all-but-push"] = "F3BC4B97D2718A0A2BC19715250524EB628A00A29D9B013758BE5E8A7630810C",
        ["a2a-all-but-push"] = "49508A01C926231DD25546277B358F28567BEDA9A3D4A6F5AC226F6667CCF35C",
        ["a2b-push-flags"] = "8683C64AA3B6F7ABFD1C196AC4FC1AB79D958A930D2475068D1B3AF6502D3848",
        ["a2u-push-flags"] = "38D3D32341933FACA1A096657F04EE4DC1B9D900F9268B0E582FEEFB45767E93",
        ["a2a-push-flags"] = "2E1C952C478C0370B0679880400548475B02CD66DDA46F374E664B2B9B5326F4",
        ["check-on-size-24"] = "6E9A73727E3AB355AE2835E9F6EF315BFF8A57EF2366018A29F41D1114A283D6",
        ["radio-size-30"] = "E5D42EF0D0E9DF51B3CFE64DDB34485097177E48A113377F5FDFC0C671632F64",
        ["push-empty-caption"] = "457842F9C50802189C52E96A6007D7E8045704C87CE7EF4D8E3A865A5F943741",
        ["choice-no-options"] = "200835DB984B922A479B6CBED62A2240889D9886976A1EDE5A2A5D3681B6416D",
    };

    private static string Hash(string cell)
    {
        using var doc = new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId };
        var p = doc.AddPage();
        var q = doc.AddPage();
        Cells[cell](doc, p, q);
        using var ms = new MemoryStream();
        doc.Save(ms);
        // A claimed cell holds the form font, compressed, and the compressed bytes depend on the runtime's compressor.
        return doc.Conformance == PdfConformance.None
            ? Convert.ToHexString(SHA256.HashData(ms.ToArray()))
            : CatalogGoldenTests.NormalisedSha256(ms.ToArray());
    }

    public static TheoryData<string> CellNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Cells.Keys)
            data.Add(name);
        return data;
    }

    [Fact]
    public void EveryCellHasARecordedHash_AndEveryRecordedHashHasACell()
    {
        Assert.Equal(Cells.Keys.Order(StringComparer.Ordinal), Recorded.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CellNames))]
    public void AValidFormDocumentKeepsItsBytes(string cell)
    {
        Assert.True(Recorded.TryGetValue(cell, out var expected), $"[\"{cell}\"] = \"{Hash(cell)}\",");
        Assert.Equal(expected, Hash(cell));
    }
}
