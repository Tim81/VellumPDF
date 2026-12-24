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
        { "H3 then H1", [2, 0], "CF7A12076BA3C0E36C7B0EA6B22F75F7C96EA4FE35D8BBEF54734E272CC1738B" },
        { "H1 then H3", [0, 2], "A0EAABB82C880DDC6E97343383FF5E00B3D0A04E969948874E19067DE6B4AC09" },
        { "H1 then H2", [0, 1], "D941E189638DD1D7C1B440F5C222C21B7810263E05E7C9E57624832E5E5AD077" },
        { "H1 H2 H3 H3 H2", [0, 1, 2, 2, 1], "13251F75CDD167C45666FF4B02CA626839B13BCBCDCA52C0B90EA5B3A7254584" },
        { "H1 H3 H5, level 9 and a negative level", [0, 2, 4, 9, -3], "78759BA717FF12B048FA48D9403743A924765BCE0A2B66233055E3EC530304E1" },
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
        { "no title", null, "en-US", null, "25D101768154549893301B2AF65104CF054DD0A4A6D45434A87D2D5AB1BC6829" },
        { "empty title", "", "en-US", null, "DAE1E78FDB9BE462198AD99C30D6D65569CF838BFE46A86758B7451A075636FD" },
        { "white-space title", "   ", "en-US", null, "66C7B8E8ABEAC588F59FEDCBFC0296BCD714D24C69BDB64FAFB9D9AEE5C361EA" },
        { "no language, undeclared paragraph", "Title", null, null, "EE1846B7B330955BE1B9385795C8D7719309D8F0A85FBC379B9B6FD5B7CC60CF" },
        { "white-space language, undeclared paragraph", "Title", "  ", null, "EE1846B7B330955BE1B9385795C8D7719309D8F0A85FBC379B9B6FD5B7CC60CF" },
        { "no language, declared paragraph", "Title", null, "nl-NL", "D6F8FCBA48A6E07DBE9CA48C59FC1B0374F9F57296465CAC90B424EE8A712C28" },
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
        { "UA-1, document language not a tag", PdfConformance.PdfUA1, "not a tag", "en", "200261A7DFC993675814F80BC367B76A1308EF2B9F368F3C72730BF3C6041A88" },
        { "UA-1, paragraph language not a tag", PdfConformance.PdfUA1, "en", "en_US", "8CE8CDC3A99026667285E5E17D155B6BB139D397A48DD756DDC5537EE5739E41" },
        { "UA-1, both well-formed", PdfConformance.PdfUA1, "en-US", "nl", "3E83C6B92F77E8C2CB8B05F84813AA9D6F577D3615BAA496152BA4AE4C3038D6" },
        { "PDF/A-2a, document language not a tag", PdfConformance.PdfA2a, "en-", "en", "EA5AB69F4D91A903B3FDF5DE510D2A2FE936A978450AA9EB21EC597A15BBC909" },
        { "PDF/A-2a, paragraph language not a tag", PdfConformance.PdfA2a, "en", "abcdefghi", "A96D87C9B9F3FB44740FA4CD23088F43388134C568CFD563147F401103D92F54" },
        { "PDF/A-2a, both well-formed", PdfConformance.PdfA2a, "x-private", "i-klingon", "ECA28AAE4728F38272BDD063FBBDB5E9BDB5A553CEBB0F6771E024C551190C46" },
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
