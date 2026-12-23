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
        // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
        { "H3 then H1", [2, 0], "8147DF710664C141B3A090BD0E6376A3F7CA2876A068E66A29E96476C9533A13" },
        { "H1 then H3", [0, 2], "E88EFEFA98C7FC3574D641E52F0E03C044820E452A872ECC051C6D7AB9CB97AD" },
        { "H1 then H2", [0, 1], "94CAF0BCD2C350564DCF4C4D28ECD8F4C73E7ED9070DE8FDB250ECE19ABF1998" },
        { "H1 H2 H3 H3 H2", [0, 1, 2, 2, 1], "C88A95B4EEDDD093920D8389796231B785ED718E6B8C053149AC28BF16D91A89" },
        { "H1 H3 H5, level 9 and a negative level", [0, 2, 4, 9, -3], "B7EC11447612B56BCBC0624F288E09760C074811E92E2E9F6F5181BB1738CF9E" },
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
        { "no title", null, "en-US", null, "031A22DD53263A96B670A660A7D33C2E647D1CB41CA87F886DDE708A9F9B16CA" },
        { "empty title", "", "en-US", null, "A93DD375EDD281EC89EC8CB757C9376469661AF01BA0B6FC64381000308EBD98" },
        { "white-space title", "   ", "en-US", null, "D01314A9934855765565D378EA806932D40379DC085C1ED3B0EC279C0997402C" },
        { "no language, undeclared paragraph", "Title", null, null, "197E6004E0AA9711175ECFA87962BA08AE7A3834F64FEC4280D0002DD645F60E" },
        { "white-space language, undeclared paragraph", "Title", "  ", null, "197E6004E0AA9711175ECFA87962BA08AE7A3834F64FEC4280D0002DD645F60E" },
        { "no language, declared paragraph", "Title", null, "nl-NL", "91846BAAA7B395DFBF83718900058A6B1EECF3F2021832331D603F104892591E" },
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
        { "UA-1, document language not a tag", PdfConformance.PdfUA1, "not a tag", "en", "0F86B3607C85658282AB99DBCDCDF115EED002AF46416D41FEC3F51E1B513E05" },
        { "UA-1, paragraph language not a tag", PdfConformance.PdfUA1, "en", "en_US", "29E43039A90025AFB7C8C7BA1F008A714C1AFAF6467D31252E71C9E246420E03" },
        { "UA-1, both well-formed", PdfConformance.PdfUA1, "en-US", "nl", "35457A5BFD3A9C57CE911A46F6D2107AE19F840F49F64EA92472E5023E24B94E" },
        { "PDF/A-2a, document language not a tag", PdfConformance.PdfA2a, "en-", "en", "906AF47F8452658EFC9567A54AC9B7D5B25600D8664B76D875F85C519E9FAE6F" },
        { "PDF/A-2a, paragraph language not a tag", PdfConformance.PdfA2a, "en", "abcdefghi", "BC5A0192D263832E68C65DCB189CDE0FDEA5F1977F05E7E5529CCABB2718C6D2" },
        { "PDF/A-2a, both well-formed", PdfConformance.PdfA2a, "x-private", "i-klingon", "18EBFD063F9D39D39BB390399EC4177D617BAFDA53CB3864F2DE6680190BFCE0" },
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
