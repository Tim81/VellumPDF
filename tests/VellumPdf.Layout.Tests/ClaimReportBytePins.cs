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
        { "H3 then H1", [2, 0], "574E9E625AE8B347663C360D5607224F1755F95596659583927F4BAC6070A811" },
        { "H1 then H3", [0, 2], "8AE56810DBC354C1EFF15DE266CBA229FA08463E6EFE8F34D89F86DDE5D1AABF" },
        { "H1 then H2", [0, 1], "1A0D07B32D85B5CBC21DF3CDD6BBA7A88B455BAF3A1A4C5CCE1A3FFCC4C3EFAD" },
        { "H1 H2 H3 H3 H2", [0, 1, 2, 2, 1], "ADD851881D7077A3A0ED21AD95F9CF4DD394C484E3E10ED294E78A5950CD891D" },
        { "H1 H3 H5, level 9 and a negative level", [0, 2, 4, 9, -3], "C9D99FDB067D1D64EFFA1ED10B0BC3D653C94BAEB88C51B462CA4FDDE9A18D40" },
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
        { "no title", null, "en-US", null, "0EA470D71115BF84772023BEEB81487CB401D5AEFBEBE73582B0458361153342" },
        { "empty title", "", "en-US", null, "A923DE9D51C435A9FCD04ADB91B45C7CC7EBD99B633AB20F29B49CB099D93DB4" },
        { "white-space title", "   ", "en-US", null, "1CE72DA312FBF56DF77373CF3464979150144B6F441A7A4930D39C35E40C3817" },
        { "no language, undeclared paragraph", "Title", null, null, "197E6004E0AA9711175ECFA87962BA08AE7A3834F64FEC4280D0002DD645F60E" },
        { "white-space language, undeclared paragraph", "Title", "  ", null, "197E6004E0AA9711175ECFA87962BA08AE7A3834F64FEC4280D0002DD645F60E" },
        { "no language, declared paragraph", "Title", null, "nl-NL", "691A6161F0FFF74345241128A34A6C75E8E59ED648F019EE01A398025A1843A2" },
        { "neither title nor language", null, null, null, "88A416D84CBE592A999C906BDFC5CCC1096F4D1F409A6DBB0864311CA26985C5" },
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
        { "UA-1, document language not a tag", PdfConformance.PdfUA1, "not a tag", "en", "9717CB6ED8D8C1A311FE44C30F08EC12E880EED6E786FAF794F97DA6AEAF7FAA" },
        { "UA-1, paragraph language not a tag", PdfConformance.PdfUA1, "en", "en_US", "1A0CBEAE7EA476B85885E8FCC3F586B6BC61D45A56E15BC49BAD312670A0112C" },
        { "UA-1, both well-formed", PdfConformance.PdfUA1, "en-US", "nl", "289B003C07ACDB8BB932D2DA27EFEDAF3FC14080BEBD02AC6A02DCA064DC7336" },
        { "PDF/A-2a, document language not a tag", PdfConformance.PdfA2a, "en-", "en", "685C5D3AAB155032747E50659710EAB6844D05D1A14199D6D81128F7718A7114" },
        { "PDF/A-2a, paragraph language not a tag", PdfConformance.PdfA2a, "en", "abcdefghi", "BE604CBDFAC4A2B7ED39580AB71B5F2A169770D8FF633ACD4790886FE1E195BD" },
        { "PDF/A-2a, both well-formed", PdfConformance.PdfA2a, "x-private", "i-klingon", "972483046D18F59B0E209E72A9D5D26240212B428E2EF3C56B1AA8528F5C201D" },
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
