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
}
