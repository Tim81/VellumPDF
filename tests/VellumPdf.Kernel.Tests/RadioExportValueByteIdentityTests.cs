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
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        ["127-ascii/None"] = "95AA595B6701BAE574E69F67D7529F149B752800DC72A21ED98FAAFCC821FF0F",
        ["127-ascii/PdfA2a"] = "436ECE3901D81AF07CFDF46DECC4CCCFD8056EC01054B7E275D8E36B66D5428F",
        ["127-ascii/PdfA2b"] = "2EF273D1EF591F8281A409B115A748F9F188881682E60BB711030CB78505A8D1",
        ["127-ascii/PdfA2u"] = "2E32BF234B0300DA3E50C1BA38BC47065A2EACE7F3E5444DDBA16B6F7FF4657F",
        ["127-ascii/PdfUA1"] = "3E993A5377CB951C9FC38671B810CB7270146B5B4C180074E5678F63933F8487",
        ["127-latin1/None"] = "4B04358E93D444C9AB58C296784DC40908756F6CA97D3E661028C2C5EF5D2788",
        ["127-latin1/PdfA2a"] = "ADA24A143AEAB05EB1517D5BB0485A95AE2F6B4F2801D0A2E7140C652B187E79",
        ["127-latin1/PdfA2b"] = "1116ED6D60B127FFCE83D3657DE993F3D398DFA87F19762560CE29F214150690",
        ["127-latin1/PdfA2u"] = "F4CCE2AE9352A9CC6644047B7600E9E7F9895660A7FF0AE96F9A045CFA548DCA",
        ["127-latin1/PdfUA1"] = "9E7065C529C1AE760C703553B4E10F80BD15528409FF843EA2FF1A09E7EE9D50",
        ["128-ascii/None"] = "CF81525D557269FB12B8239B1F28AF08FFFD15E843A75D49AAA969B5A63CA63C",
        ["128-ascii/PdfUA1"] = "ACD56655F5D503EF5E722F2D0D885084EB95ED528851838C2C1C23F893462F4B",
        ["128-latin1/None"] = "E109BB9F84F51E345F4498A70E42F8E7C13E24C9190444EFEEDCA81CA4115120",
        ["128-latin1/PdfUA1"] = "6A5EC9AF13D8FA9F6360D987571DF344C7CE4CF48B0AD723A7EAC5FEFA8D75EE",
        ["ascii/None"] = "94D1392B746880529A197F70165063DB60833FF3A848FEA7F307A4D327A0DA82",
        ["ascii/PdfA2a"] = "70AEAFF4861178348364F6610CA447BD1671A40023C8FE168E99BEFAF58AC76D",
        ["ascii/PdfA2b"] = "6BD660E1DED4C34B099582DE220CCB1552CC9A861D3BF7B8D4F7E626E67EF4EA",
        ["ascii/PdfA2u"] = "EDBCF6D3176CBCA4EC6D6C69E1E6CC2D09C5E8A747523D59367CBC501D4FDE7A",
        ["ascii/PdfUA1"] = "7C20B68D042BA8511051527A4A6B4C0C029964166EADCCB8F653933FD947A8EA",
        ["digits/None"] = "0ECBD59699B2393D8C3D7B27E169B2CEC090C3ACE7DD1E682F2C94A9A85B5BA0",
        ["digits/PdfA2a"] = "8BBC6CB930E4BDC262E1748C6BA2E425C8F58EC677178536427E428C331D8BA3",
        ["digits/PdfA2b"] = "AC0487A80670AA244D0C987615AFDB1EDEE38BA1CA9460DF853E969F80D80597",
        ["digits/PdfA2u"] = "B5BAC3F339D901768E109B6AF60D02E422FC888C281DF4E7C0FD52A7B035893B",
        ["digits/PdfUA1"] = "AEF01C8A45DC2682F3599B1C381B1A68BF7EA1F33B1E19B65018336148CC8364",
        ["latin1/None"] = "B5821AD061A962615D881E95EFBB268D0551423AB56D3DF5E99BDFD0C418CA42",
        ["latin1/PdfA2a"] = "160290291DADEC694E39B723F496F5C7D231D6203078223A532C13AA3AAA4FAD",
        ["latin1/PdfA2b"] = "36CCA8CB448F196BD3F38C10809EFF52682B9BC3BA5BF8D1EB1947E9B14A36DB",
        ["latin1/PdfA2u"] = "B9DECBACBBE390084B86B26C03BE77DE4E679825C0DC92F4D8F772768A0BC75E",
        ["latin1/PdfUA1"] = "E567042B14F59D3164C37C4759A0A34B6CB8D37221D8A1C31645321CCD310F9B",
        ["near-off/None"] = "421016C5BF7E3D41B7EE861C4775EB6111D8AF188E2AB91F29685A0B3B6355DF",
        ["near-off/PdfA2a"] = "C91274A432FA547D0EE65759C72D27DC6AE77790682448E37A55BCCC9059B278",
        ["near-off/PdfA2b"] = "17147D5718070316E659A7C45A394EFD5DFCF7E928BC50EE708DEBC5B2CC037E",
        ["near-off/PdfA2u"] = "468F0EC3B3EA56068C7C5F1212A562E7E1D3A7998C1B0A2D4CBD6CFBE66F5C30",
        ["near-off/PdfUA1"] = "E462CDBE63D8EBDCC17693F73894B621A126F65982682C124C18EE0FCB85A8FB",
        ["none-selected/None"] = "DC58F43716FEF5BF8A751D269C710696C30AFBFB37136D02B502EA90D57CBC77",
        ["none-selected/PdfA2a"] = "08EACE566CD549B9EE62659F8B3D62D176A3D6F4BCD6A77A80DCA38BD89A8D1B",
        ["none-selected/PdfA2b"] = "4BF61EE9658CD2D222E8271718D20FDA1A9277D499FBD331FE9942DCE06A2388",
        ["none-selected/PdfA2u"] = "689A6D7936F27EFF9BF0ECB16C833B6092FAED32321FFF5CBF2451FA709B842F",
        ["none-selected/PdfUA1"] = "22EF222F8E413C8BF741EF0ECB2277922BEE49E479C9E334E9D4E1B7B52BFA2C",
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
