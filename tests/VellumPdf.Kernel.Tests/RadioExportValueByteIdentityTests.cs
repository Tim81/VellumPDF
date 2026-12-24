// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Document;
using VellumPdf.Forms;
using VellumPdf.Signing;
using static VellumPdf.Kernel.Tests.ConformanceAuditG1Support;
using static VellumPdf.Kernel.Tests.ConformanceAuditG6Support;

namespace VellumPdf.Kernel.Tests;

/// <summary>
/// A radio group that needs no <c>/Opt</c> array keeps its bytes (#740). Each hash covers the save,
/// the asynchronous save, object streams, linearization and the file prepared for signing, and was
/// recorded on commit d998a8d7, before the change. The cells with a claim were recorded again with
/// #671, which draws the radio dot as a path under a claim. An encrypted save is not pinned: its bytes
/// are random.
/// </summary>
public sealed class RadioExportValueByteIdentityTests
{
    // A value of 128 bytes needs /Opt under PDF/A, so those two groups are pinned without that claim.
    private static readonly Dictionary<string, (string[] Values, int Selected)> Groups = new(StringComparer.Ordinal)
    {
        ["ascii"] = (["A", "B", "C"], 1),
        ["none-selected"] = (["A", "B"], -1),
        ["latin1"] = (["\u00E9", "\u0001", "\u001B", "\u0080", "\u00FF"], 0),
        ["near-off"] = (["off", "OFF", "Off ", "a b", "#"], 4),
        ["digits"] = (["1", "0"], 0),
        ["127-ascii"] = ([new string('a', 127), "B"], 0),
        ["127-latin1"] = ([new string('\u00E9', 127), new string('#', 127)], 1),
        ["128-ascii"] = ([new string('a', 128), "B"], 0),
        ["128-latin1"] = ([new string('\u00E9', 128), "B"], 0),
    };

    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["127-ascii/None"] = "88B2B2DF451B7EA940271B98588908F46C39EB57D549662461E15C05040B5A96",
        ["127-ascii/PdfA2a"] = "09AF20C56D65A3FC1476FE23B571F265B9D1C410842CE26DAC310F945BECF552",
        ["127-ascii/PdfA2b"] = "7976C0CE2C57BEAA9906FA944A19533D73D8537B59634B508A81ACEE02593941",
        ["127-ascii/PdfA2u"] = "FB984D0864153777DDB0B0BD3FE1909DA393B3D41A2F3F03C99EC59F86775F2F",
        ["127-ascii/PdfUA1"] = "7AC89CA8DEBBC3D6B873FB52D3EC5E07A120F8BFE72E2BAE71A690CA002FDC2A",
        ["127-latin1/None"] = "DD1AC68DD5C560707A43DE6ED6BF822CAB5ED8F62CCC0DC3711F1C3495FE819D",
        ["127-latin1/PdfA2a"] = "D74B01DDECB9CF3D100248156EBCBAA5356126E40DC4EDECF02FDC884B599A33",
        ["127-latin1/PdfA2b"] = "AD18E02933BE0D4F30D765C81601DCD1ACA7CEC7244B2C12B7D193F8F747C2D5",
        ["127-latin1/PdfA2u"] = "A3659D216FBBB8B543E68BD1A8BC549B918BD23371B4BB7DE7C8137489D763E1",
        ["127-latin1/PdfUA1"] = "AB72233389002D9C41F635CEA5951BF224B8E5C06AC37E3F58313E8B3A8515C2",
        ["128-ascii/None"] = "CC3F4B6D0E5BFDC4D9D40CA71FB44F2283442A72264861D7095A23DE9AA683C3",
        ["128-ascii/PdfUA1"] = "AB57DF0E38215F1DB5AD3778CEEFF98EF858E65F3AFB6D0EC67C5691470246E6",
        ["128-latin1/None"] = "40FB9F811784AB6EC57453E3FD86E648D7B1657B466C881DB44090D94C713E17",
        ["128-latin1/PdfUA1"] = "821EB6C303C0AFE05F41EB247CA7A49C936E39C25B9BE727C79CCB4E4EEB9E8F",
        ["ascii/None"] = "C9FE0A9BE3A732C00A3D3F11ECDE20ACE825377C6DE6B4DE0947A462C0A24C27",
        ["ascii/PdfA2a"] = "B0556382A0DFF39F49D1DE51B08EF0A5C3956450B55FCE4EA646F8740490158C",
        ["ascii/PdfA2b"] = "421E3B79ECD98E5E8F8CE671196B90752649473E4795729D8677B112129991DC",
        ["ascii/PdfA2u"] = "09770E0963214A83BA3E25F86AD9C2EAAD9234F4BB50641610434FC5F5B5941C",
        ["ascii/PdfUA1"] = "2D784E0716B7D2CA3EF3778C02646CF49E270279FDD3C272755537BFD421D498",
        ["digits/None"] = "EDF78E8F9A150727C1228553FCAEC2980EB5FE50BBA0BBEC6A234A770782DA16",
        ["digits/PdfA2a"] = "B8C4B34CE61F0871AC5EBDE785BD6EF81A7573C12F0847E94D99D989EBF1F2B5",
        ["digits/PdfA2b"] = "A4037EA22BB7C3777B4213B7F3BA30C466BDD9235A03B922C266596EBC256D1D",
        ["digits/PdfA2u"] = "FE3DD69EE14B250F8C8E3CCDE4A60BBECB1ED36361D6AECC0E5FE40C73BDE0C2",
        ["digits/PdfUA1"] = "5AA08F47B7867A3BFC2A562D69A1A5D99CF09C45769E732535DBB5AC5E0C7362",
        ["latin1/None"] = "EE05F227593FCF43F742F12F1C1FAD4FA1915E109408DAEFF339118E9D8CB801",
        ["latin1/PdfA2a"] = "D19399A101AADBFC6074F5D9F984367D1FFD1FD630D9BE202694E2C4A5021B34",
        ["latin1/PdfA2b"] = "DFF98E826B30D8E7FF3D50444318D3E4EB3DEBE3FFF3CF7F7614889DBDF12371",
        ["latin1/PdfA2u"] = "BCBDB3EF313E6843D88B04EED597AA2C7F5A8ABCA330113AF161EEFBB4D01E75",
        ["latin1/PdfUA1"] = "25447AEE63DA6178E80E74B66A60FC42830AEEFEEC8402D0B3A759160CD322B9",
        ["near-off/None"] = "6E4D992C76C2F72D4FF35A798494AEE83D20F7408AE1E9B4AE86E890D53DA0AD",
        ["near-off/PdfA2a"] = "1B6EA79075F629EE316B8328CD662AA86F055C66758E4C259148698C50D942C4",
        ["near-off/PdfA2b"] = "528E499ADC68849964273E80951086426F78D23058AD00D8B042B3D860B4B822",
        ["near-off/PdfA2u"] = "378109ED0DD775E3D115099E80E76F3F7A480B63AF104712E9DC57D3B626E2A0",
        ["near-off/PdfUA1"] = "E65334F19F37BF2D9F7E1F197D43EE6BADF02177EE2898142E3CD3A9CA275C6C",
        ["none-selected/None"] = "71E360077685ADE6A3B04E8BBC8D8B4F00B5929DB2E7397BFCED9FBE513F11F3",
        ["none-selected/PdfA2a"] = "6487A10554E492D971373FF4DD8E7EF636EA5CE260332D6624663A702E1ABFE6",
        ["none-selected/PdfA2b"] = "7979CA6B366B670B6E26003D4588C2FEF6330F6E917768D2D31039773F3C82C6",
        ["none-selected/PdfA2u"] = "F48D8BE58B0452BF9EBE96900ADA72D34097011D506036AB77C9618BA57C9C67",
        ["none-selected/PdfUA1"] = "6D291B8D9551FC14F7EC7B785C2E67E366578A21E146BAA50356205AA381F167",
    };

    public static TheoryData<string, PdfConformance> Cells()
    {
        var data = new TheoryData<string, PdfConformance>();
        foreach (var group in Groups.Keys)
        {
            foreach (var claim in Claims)
            {
                if (group.StartsWith("128", StringComparison.Ordinal) && claim is not (PdfConformance.None or PdfConformance.PdfUA1))
                    continue;
                data.Add(group, claim);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public async Task A_group_that_needs_no_Opt_keeps_its_bytes(string group, PdfConformance claim)
    {
        var hashes = new List<string>();
        foreach (var path in new[] { "plain", "async", "object streams", "linearized", "prepared" })
        {
            var (values, selected) = Groups[group];
            var doc = NewDocument(claim);
            var page = doc.AddPage();
            doc.AddRadioButtonGroup(
                "r",
                [.. values.Select((v, i) => new RadioOption(page, new PdfRectangle(72, 400 - 30 * i, 92, 420 - 30 * i), v))],
                selected < 0 ? null : values[selected]);
            FormTagging.ForUa1(doc, [.. values.Select(v => ("r", (string?)v))]);
            hashes.Add(Convert.ToHexString(SHA256.HashData(await Write(doc, path))));
        }

        var actual = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(string.Concat(hashes))));
        var key = $"{group}/{claim}";
        Assert.True(Recorded.TryGetValue(key, out var expected), $"[\"{key}\"] = \"{actual}\",");
        Assert.Equal(expected, actual);
    }

    private static async Task<byte[]> Write(PdfDocument doc, string path)
    {
        using var ms = new MemoryStream();
        switch (path)
        {
            case "async":
                await doc.SaveAsync(ms, TestContext.Current.CancellationToken);
                return ms.ToArray();
            case "object streams":
                doc.UseObjectStreams = true;
                return Save(doc);
            case "linearized":
                doc.Linearize = true;
                return Save(doc);
            case "prepared":
                return doc.PrepareForSigning(new SignaturePlaceholderOptions { SigningTime = Pinned });
            default:
                return Save(doc);
        }
    }
}
