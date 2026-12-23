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
/// recorded on commit d998a8d7, before the change. An encrypted save is not pinned: its bytes are
/// random.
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
        ["127-ascii/PdfA2a"] = "14099D98EB9379F4F277A91CE49904A59CD9C2CA8B7280602B1FC81497006697",
        ["127-ascii/PdfA2b"] = "A37C214093A31D3FE82FF84E41E0CD7B4A9B42270C9CE9E91D3A27330D107A26",
        ["127-ascii/PdfA2u"] = "FF6BA570D1286C8F214FB48BA22EEF32811ACC300930ACF139BCCA6C36A0FC7C",
        ["127-ascii/PdfUA1"] = "61E7B8A4DD25636BD5B5396899C24E0E3DBB8AB2D76B95A9CADEE4FDCD64A9C2",
        ["127-latin1/None"] = "DD1AC68DD5C560707A43DE6ED6BF822CAB5ED8F62CCC0DC3711F1C3495FE819D",
        ["127-latin1/PdfA2a"] = "6B09DB1886263EDC7F67882D66428B80C3CC2BB203BC1288B4BDFC8A0045C79F",
        ["127-latin1/PdfA2b"] = "4B82475A5F56AC8D0F4C8CB9AD81287B1E8DD89F7EFDD86A6B96CFEC9B1BE29A",
        ["127-latin1/PdfA2u"] = "5F41DD18EA31FE275E871B086AF6802BBF308586A0F97D8111A4AD7D1E4D6211",
        ["127-latin1/PdfUA1"] = "021D57DA3DF43BD201758D05BAB96CA1A619B2A0DCBD724393B03AE9211D9F7D",
        ["128-ascii/None"] = "CC3F4B6D0E5BFDC4D9D40CA71FB44F2283442A72264861D7095A23DE9AA683C3",
        ["128-ascii/PdfUA1"] = "0BA8D0CAD2B601B789EDE9D95EDA1F32D1E498485356DFD8C3B50757EB26EE6F",
        ["128-latin1/None"] = "40FB9F811784AB6EC57453E3FD86E648D7B1657B466C881DB44090D94C713E17",
        ["128-latin1/PdfUA1"] = "39566C2AF9A625DFD521A69C3E66D9EFE97E3621BC78FDB4F6831791135DAFB6",
        ["ascii/None"] = "C9FE0A9BE3A732C00A3D3F11ECDE20ACE825377C6DE6B4DE0947A462C0A24C27",
        ["ascii/PdfA2a"] = "BD063ECA43F6B59BB85A7F8FAEE289991D9E3A81F39003F73971FE09A5CF9B69",
        ["ascii/PdfA2b"] = "30CD64496B6D8C02CF1F8882E12794ABCAED04EC0368F4B96DED29795EF69E43",
        ["ascii/PdfA2u"] = "9B6361AA231489B43A1307D6FC5F8C8103CD0D6597A34FB28638681BEFB17D3B",
        ["ascii/PdfUA1"] = "5F335058AB62AA9D032D151CFFE474130762E4553C8F66FB4AA9B17F21E674C8",
        ["digits/None"] = "EDF78E8F9A150727C1228553FCAEC2980EB5FE50BBA0BBEC6A234A770782DA16",
        ["digits/PdfA2a"] = "4B09BA5054575F974D3BCBE8F7C1C64620E81D12D813D10FFC11031D278FF905",
        ["digits/PdfA2b"] = "1786685B4A3E7B39BC32ACFDE15F3DFAA17022B33A61E97CCEB44539F5D23494",
        ["digits/PdfA2u"] = "AF8E9074149860D167E822B2F78CBBB415FD76818D04E58521D96C90B173D2D6",
        ["digits/PdfUA1"] = "5F416A91CEE95DE135384DC38ECFD066B9B5D52EFCC3A25543708C5245ECA432",
        ["latin1/None"] = "EE05F227593FCF43F742F12F1C1FAD4FA1915E109408DAEFF339118E9D8CB801",
        ["latin1/PdfA2a"] = "A7AE5B37367B84B3F507738E15BAEA80A2ADADAEF1D408DB9721B1237F48EA2F",
        ["latin1/PdfA2b"] = "3CA4EB128AA6FF91779CA2B9759AC7784FC8A75A9582720FF205E49AD9B8208E",
        ["latin1/PdfA2u"] = "3BC57CCDE014562D64D0581FC3AB55B8563B33906F9BAEF8C95C8135E9A840D6",
        ["latin1/PdfUA1"] = "7AAE5A58ABE8FA24FD7EBEF6CB613E0F2BC662281B010C294AB2F5B99F90FF2C",
        ["near-off/None"] = "6E4D992C76C2F72D4FF35A798494AEE83D20F7408AE1E9B4AE86E890D53DA0AD",
        ["near-off/PdfA2a"] = "ECA4E36F3AB2A067B0523AA07B35705755F32EEC0FC1368B485AFE5A3058D1A6",
        ["near-off/PdfA2b"] = "0234CE93C66389D1437C3932D6102C92AFA50AD1DFB3F7BF85B1C925DEE62769",
        ["near-off/PdfA2u"] = "45DB87C9BDEA653A975065EE2D08952BBD53E9AB825C21D02DDE9FB98117AE12",
        ["near-off/PdfUA1"] = "C67089701B857DC71A55B56495283620F83D7EEAFFDDA5BBC35E92FC5415C1BB",
        ["none-selected/None"] = "71E360077685ADE6A3B04E8BBC8D8B4F00B5929DB2E7397BFCED9FBE513F11F3",
        ["none-selected/PdfA2a"] = "50349F6E0A03404C59AD3077B798F696B515A471590D4867CEADE2CBE8C956E6",
        ["none-selected/PdfA2b"] = "E3421EB2EC55E5644E89CF967F77B79B27F18D54C84BCA174588267F79358959",
        ["none-selected/PdfA2u"] = "2818876E61123FC0135584FADB6CF20E5307BF6EE5B2380BBB9AAC76625822DF",
        ["none-selected/PdfUA1"] = "42CD584F60442BB456369B35C1EA85E75F9898E659A2E5E85BB685F453D0DBC0",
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
