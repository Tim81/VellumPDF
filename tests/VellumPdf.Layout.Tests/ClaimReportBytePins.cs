// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// The whole saved file of each document the claim reports (#767, #748, #749) are about, pinned as
/// a SHA-256. Each hash was computed at 7c873852, before the reports existed, so a report that
/// changed one byte of the file would fail here. The documents are built with
/// <see cref="ClaimReportSupport"/> and read nothing from the diagnostics.
/// </summary>
public sealed class ClaimReportBytePins
{
    public static TheoryData<string, int[], string> HeadingFiles => new()
    {
        // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
        { "H3 then H1", [2, 0], "6A844348046C5063D1EEBE4B86CE5B6A68F6CB29E61E409534555A5E360C2894" },
        { "H1 then H3", [0, 2], "0B2B208EFA32060E23B9CACF8A9DB15A56CEF812579DFE4CD7A65999C2D451A1" },
        { "H1 then H2", [0, 1], "DC7455B029A631509012EF3985D8B6FA564AD83B9DED891BA520A57B3F333844" },
        { "H1 H2 H3 H3 H2", [0, 1, 2, 2, 1], "291487AA4522B4FECCEDB7F344846301A2DBFA212ECC9F6AA473F884A851AB2D" },
        { "H1 H3 H5, level 9 and a negative level", [0, 2, 4, 9, -3], "547F7A8EBB20B1DE8030DE2029B66C4DFD025E8EF0A8D196F9A9EEA658F09E11" },
    };

    [Theory]
    [MemberData(nameof(HeadingFiles))]
    public void HeadingLevels_underPdfUa1_saveTheFileThatWasSavedBeforeTheReport(string name, int[] levels, string sha256)
    {
        var bytes = ClaimReportSupport.Save(ClaimReportSupport.WithLevels(PdfConformance.PdfUA1, levels));
        Assert.True(sha256 == ClaimReportSupport.Sha256(bytes), $"{name}: {ClaimReportSupport.Sha256(bytes)}");
    }

    public static TheoryData<string, string?, string?, string?, string> TitleAndLanguageFiles => new()
    {
        { "no title", null, "en-US", null, "CEEA6419503744ACC82D719A0CBF49B09744341A6F24E228E1F1A5568C8E0DDD" },
        { "empty title", "", "en-US", null, "BC8739C57A99C54A138BADA080E8CB4411C442A239275243B75936C30A05294E" },
        { "white-space title", "   ", "en-US", null, "51502231FC1F3D4865B83F3C0B8AB91C08EC56B334FB2E500FB5FEAF8E18256D" },
        { "no language, undeclared paragraph", "Title", null, null, "EE1846B7B330955BE1B9385795C8D7719309D8F0A85FBC379B9B6FD5B7CC60CF" },
        { "white-space language, undeclared paragraph", "Title", "  ", null, "EE1846B7B330955BE1B9385795C8D7719309D8F0A85FBC379B9B6FD5B7CC60CF" },
        { "no language, declared paragraph", "Title", null, "nl-NL", "A43739611ED82053266ACA500098F61182B287104BB6B048FABC2FA5055A935A" },
        { "neither title nor language", null, null, null, "44821CB5996E590C0958E14D46D47F1B44EB02FA110E905901B63D74CC36F5BB" },
    };

    [Theory]
    [MemberData(nameof(TitleAndLanguageFiles))]
    public void TitleAndLanguage_underPdfUa1_saveTheFileThatWasSavedBeforeTheReport(
        string name, string? title, string? language, string? paragraphLanguage, string sha256)
    {
        var doc = ClaimReportSupport.TitleAndLanguage(
            title, language, (d, s) => d.Add(new Elements.Paragraph("text", s) { Language = paragraphLanguage }));
        var bytes = ClaimReportSupport.Save(doc);
        Assert.True(sha256 == ClaimReportSupport.Sha256(bytes), $"{name}: {ClaimReportSupport.Sha256(bytes)}");
    }

    public static TheoryData<string, PdfConformance, string?, string?, string> LanguageFiles => new()
    {
        { "UA-1, document language not a tag", PdfConformance.PdfUA1, "not a tag", "en", "0A256FECF02BAEF3E58E919F2EE723F8400DD238621BF08482CFD61DE62B404A" },
        { "UA-1, paragraph language not a tag", PdfConformance.PdfUA1, "en", "en_US", "8F801E591AF3254AE703EBB32530AABFD864A4F39DD018B1FA29E2DB3005786A" },
        { "UA-1, both well-formed", PdfConformance.PdfUA1, "en-US", "nl", "E60AE5E19EA29D3741D35C40566B6B03067A070E944011AE7D4E40FDCF8EB700" },
        { "PDF/A-2a, document language not a tag", PdfConformance.PdfA2a, "en-", "en", "B022A7F066053FC54BD9B69C4357F75031F85FC24674B7B56A639EF39F3A2A48" },
        { "PDF/A-2a, paragraph language not a tag", PdfConformance.PdfA2a, "en", "abcdefghi", "CC6EDB8738338AA5134EEC631792DFD8D7133F22CAC3BDC2C8AC4AFEDB0D7A4A" },
        { "PDF/A-2a, both well-formed", PdfConformance.PdfA2a, "x-private", "i-klingon", "28AD8E7059A957658554FD16BB857253DDEF747189FDF398D46E35B9D375CD76" },
    };

    [Theory]
    [MemberData(nameof(LanguageFiles))]
    public void Languages_underAnyClaim_saveTheFileThatWasSavedBeforeTheReport(
        string name, PdfConformance claim, string? documentLanguage, string? paragraphLanguage, string sha256)
    {
        var bytes = ClaimReportSupport.Save(ClaimReportSupport.WithLanguages(claim, documentLanguage, paragraphLanguage));
        Assert.True(sha256 == ClaimReportSupport.Sha256(bytes), $"{name}: {ClaimReportSupport.Sha256(bytes)}");
    }
}
