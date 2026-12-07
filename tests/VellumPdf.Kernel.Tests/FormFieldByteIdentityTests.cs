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
/// <see cref="PdfDocument.DocumentId"/>. Each cell is recorded below as the SHA-256 of the saved
/// file, taken on commit c99ee72c, before any of the four changes. A radio group with no selection
/// and a choice field with neither options nor selection are not in the population: their bytes
/// change on purpose (#773, #775).
/// </summary>
public sealed class FormFieldByteIdentityTests
{
    private static readonly DateTimeOffset Pinned = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
    private static readonly byte[] PinnedId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    private static PdfRectangle Box(double y) => new(72, y, 272, y + 20);

    private static readonly FormFieldOptions Flags = new() { ReadOnly = true, Required = true, Multiline = true, FontSize = 9 };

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
        ["all-kinds"] = (d, p, q) =>
        {
            d.AddTextField(p, "t", Box(700), "hello");
            d.AddCheckBox(p, "c", Box(660), true);
            d.AddChoiceField(q, "ch", Box(700), ["x", "y"], "y");
            d.AddRadioButtonGroup("rg", Radios(p, q), "B");
            d.AddPushButton(q, "b", Box(500), "Go");
        },
    };

    private static RadioOption[] Radios(PdfPage first, PdfPage second) =>
    [
        new RadioOption(first, Box(600), "A"),
        new RadioOption(first, Box(560), "B"),
        new RadioOption(second, Box(520), "C"),
    ];

    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["all-kinds"] = "823FB18E0C4E6F69C33557DCC2E28D252B2C252C444C5F4E9254ECAD348B28B6",
        ["check-off"] = "01D5BBA58B87E5FED9D5BC4F1432E5F3D87D36845D9E49F3E46911CC6397BA92",
        ["check-on"] = "B1A117A40251571CBFF6154A9A6DD497BC3A05AF3E9D62DEB2A44242BBA04C9F",
        ["check-on-flags"] = "AADE2B22A7EB1E9C7D413582A7CBA205E3222B173E2B74F52F63A9F27546F66C",
        ["choice-combo-first"] = "BEACBE93CF6EBB413935FF28588469914111CF8C1C15753EF917E2E243EB29C7",
        ["choice-combo-middle"] = "D96AC1B6FBEBB0A0EB1126F0300AAF784CBEA7B95FFB3E6BC4715F2E771D7ED7",
        ["choice-combo-no-selection"] = "BEACBE93CF6EBB413935FF28588469914111CF8C1C15753EF917E2E243EB29C7",
        ["choice-list-last"] = "D4ABC6DE670BFB2492C4F4315DE25812508D8C6DF3AB2B3BBB2274997632D122",
        ["choice-list-no-selection"] = "A5702D96752B80D536CA16ADF4BEA9085703843AABD279D40F6072CC403E1818",
        ["choice-one-option-flags"] = "914E6DF9813FE4EFC8C5BC0C9DB27AEDA8C4AF2F8276F26363AD6A7DBCB1170B",
        ["choice-text-options"] = "5B409976FFDBFFDFBA817E1A8038B537BFC1770BCAA11B17228EE6ECA7F1F6B7",
        ["push"] = "B78BAA6538CD17B8E75F909B3C250112EDA30A1FA5F66AF941E9C7C2B0E99E27",
        ["push-flags"] = "E1D7CC11454B5625B87C01A71AE221EAD9B14E6767485E0047E95F84FB103169",
        ["radio-first"] = "9F4566160F8252D2F01DBC81E6996D7E5C4080F0CBF24539A92D761166C357A4",
        ["radio-last-flags"] = "4F4CA95846743E9ACB82AA55F8FE513FA0BFB99A4CB44605CA35934BA1F65FC9",
        ["radio-middle"] = "7CE5D05AEAFC68144B00DB594883AB361432980DE9C52E0BB600C2F5C7F8EE7C",
        ["radio-one-button"] = "18C9AA17D732D3915B8DC9F15E5AA9A5C66BA502A65733955236918DE4036D36",
        ["radio-two-pages"] = "B4EF4288CB3B354F01A630038F071230E3AFC5DC7D65F423141010C65F8F18D9",
        ["text-default"] = "3A5D5E48FEEA3E2148A7D733BA64AB7791C73B3DA8026E4D893AD8BFC6BBA086",
        ["text-name-chars"] = "CE4BCDC1881092A27D5140CAD4931665F229169B3C6D09EC3CE9800936D70981",
        ["text-value"] = "04123EB5E1FE76FFCDF10D98FF8CA27F8B9E8AD687D77B1FB1FBC1E1BD152010",
        ["text-value-flags"] = "970FC64ABD927CAA2FF5855FC6014DA824B3FAB545F25CB491F25BF2D56EEB10",
    };

    private static string Hash(string cell)
    {
        using var doc = new PdfDocument { Timestamp = Pinned, DocumentId = PinnedId };
        var p = doc.AddPage();
        var q = doc.AddPage();
        Cells[cell](doc, p, q);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return Convert.ToHexString(SHA256.HashData(ms.ToArray()));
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
