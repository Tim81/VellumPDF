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
        ["127-ascii/None"] = "95AA595B6701BAE574E69F67D7529F149B752800DC72A21ED98FAAFCC821FF0F",
        ["127-ascii/PdfA2a"] = "2D0CF9309BEE763F41A4C352A687F4143177457339A2C856EEE3D87AF2666660",
        ["127-ascii/PdfA2b"] = "B19335BE984F94FA33A64E97E9964683FD3EC0FD6035A62737F09D2C509C6ED6",
        ["127-ascii/PdfA2u"] = "9D877DE34EBD12FE9E99E2A5B18F1FE0286AF9AC7AC521A4EF16C8B1BD003E4D",
        ["127-ascii/PdfUA1"] = "633A8BDEBF704642A1539D3382BC9C7A65CFAC9D08F8AE7DF5AE813EB82C86B0",
        ["127-latin1/None"] = "4B04358E93D444C9AB58C296784DC40908756F6CA97D3E661028C2C5EF5D2788",
        ["127-latin1/PdfA2a"] = "D4C9F31598482436DACBE27B86BD4FFFDB57A0B19E65141BC67AB82C9CC2825D",
        ["127-latin1/PdfA2b"] = "030838291A5C9CE073E8BE17C6F85646813DB112EBDEA6CA7D089C0A0EF18B3B",
        ["127-latin1/PdfA2u"] = "47A62D1ACA97F3C7FA19491A13369ED1AE9CB3E7D515AA8CE50ED52A6134E1D3",
        ["127-latin1/PdfUA1"] = "6D8F04C34F730422B34412E82E6DCACA2AE8A9CB5AF069FEEAE2F9819A8ED3DA",
        ["128-ascii/None"] = "CF81525D557269FB12B8239B1F28AF08FFFD15E843A75D49AAA969B5A63CA63C",
        ["128-ascii/PdfUA1"] = "088D19B867F011173C48CF61F259C5624B1D6BDBB4E01030E9FA40F37259C959",
        ["128-latin1/None"] = "E109BB9F84F51E345F4498A70E42F8E7C13E24C9190444EFEEDCA81CA4115120",
        ["128-latin1/PdfUA1"] = "35A7367FA30484A47650DFFE786135FCDD702B83C550DDC36BE6D004B6E72D6F",
        ["ascii/None"] = "94D1392B746880529A197F70165063DB60833FF3A848FEA7F307A4D327A0DA82",
        ["ascii/PdfA2a"] = "EEE7EB64D88C59FC398D5385CFBFC3C39903C3EAC574E4E7DCDFB40A62F056D5",
        ["ascii/PdfA2b"] = "05EE5E94A7AAD6E54F20A5436159E35C6E7AD56A86AC6B9C10C61BB3B9F8FF18",
        ["ascii/PdfA2u"] = "766417DEA12E01B6D9930AE8F56B145228E217C428D7993A5AAE939916C1EEB6",
        ["ascii/PdfUA1"] = "B6DC066ADF7C9B8B2939E35CC4266E13D1C307E30A5F1256821313C39D8E2D83",
        ["digits/None"] = "0ECBD59699B2393D8C3D7B27E169B2CEC090C3ACE7DD1E682F2C94A9A85B5BA0",
        ["digits/PdfA2a"] = "2295228E3B198BAD4BA84764C7698B5976A280195FF0DD6F739EA81964DC41FC",
        ["digits/PdfA2b"] = "8CFC2A494742909C233D29698AEC27472FC0B40C596B187CE70B85404DFE8793",
        ["digits/PdfA2u"] = "033C2A5AB0FEB5FDBFFC7A06616EE38594441CCFBAB2E3463F2FF11FE36D8199",
        ["digits/PdfUA1"] = "D31C165982D8F5AEBBAA7AD00F9CD95663AF626857E71B6F4714043B6C2CDB50",
        ["latin1/None"] = "B5821AD061A962615D881E95EFBB268D0551423AB56D3DF5E99BDFD0C418CA42",
        ["latin1/PdfA2a"] = "4BFEC91A19668B579E83458932273FC5ECDF7B7FC5DC90CFCA7450C9B631733D",
        ["latin1/PdfA2b"] = "3E309A3049AFEC662B3AA0BC35078D933FB5312EFD6836040C3503BD4E97A2EB",
        ["latin1/PdfA2u"] = "120F7BCFE13C409CBADACF48EBD208CFFD233C232BA1C322352D3341A07CB17A",
        ["latin1/PdfUA1"] = "618C981F267F422AF8279690727CBC7CCDE87F031A4AE8D56224C327C23FD8CF",
        ["near-off/None"] = "421016C5BF7E3D41B7EE861C4775EB6111D8AF188E2AB91F29685A0B3B6355DF",
        ["near-off/PdfA2a"] = "E2445C65AE333E30E9F82B2A5378A9F743079056633E8BD8BC332BC77526A754",
        ["near-off/PdfA2b"] = "E4FE6E7F1179D5EED1F85A712CD2783AB9FF30C2A6214121EF29B8376E52C5C2",
        ["near-off/PdfA2u"] = "14B69E4267A0099F3B5A4F9E0E0734A9DC0E51E68A6353F98C986265DD64F9A7",
        ["near-off/PdfUA1"] = "030D316552115495CB57F30FB48477C7DBD5164234176328BD8894CAA40D6D00",
        ["none-selected/None"] = "DC58F43716FEF5BF8A751D269C710696C30AFBFB37136D02B502EA90D57CBC77",
        ["none-selected/PdfA2a"] = "B7B8DC70639572AD83DD4B0935EEAE8B2B2C2AC50207A210508CC73CC09AA59B",
        ["none-selected/PdfA2b"] = "2B9575FFFF9F50D3C431F2C2A18C360D63B8B21D5D4BE241F4CD136E9B3AF95D",
        ["none-selected/PdfA2u"] = "480A5F3B8DCE7C765D695E06A6A20C4B344F2853F907A452C79A7D5F0B5E02F8",
        ["none-selected/PdfUA1"] = "57809346FE325282BE3F8F85BBDA13829579A9F2B3CFD366D9CF43F3FADA3429",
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
