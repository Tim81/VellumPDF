// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using VellumPdf.Canvas;
using VellumPdf.Document;
using VellumPdf.Fonts;

namespace VellumPdf.Kernel.Tests;

/// <summary>A tagged document built with the members that predate the property-list members keeps its bytes.</summary>
public sealed class PdfCanvasPropertyListGoldenTests
{
    private static byte[] Tagged(string? language)
    {
        using var doc = new PdfDocument
        {
            Tagged = true,
            Language = language,
            Timestamp = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        var page = doc.AddPage(PageSize.A4);
        var canvas = new PdfCanvas(page);
        canvas.BeginArtifactMarkedContent().Rectangle(10, 10, 100, 1).Fill().EndMarkedContent();
        var mcid = canvas.BeginMarkedContent("P");
        canvas.BeginText().SetFont(new PdfFontResource(Standard14.Helvetica, "F1"), 12)
            .MoveTextPosition(72, 720).ShowText("Hello").EndText().EndMarkedContent();
        canvas.Finish();
        doc.RegisterStructElem(new PdfStructElem("P") { Page = page, Mcid = mcid });

        var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    // Recorded on main at 3b3420d4, before any source change.
    [Theory]
    [InlineData(null, "D1A44773183D17CC3799ABB9656E15332767CC35D5DB131AC4883DBA9FD0B1D7")]
    // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
    [InlineData("en", "40F5B91FE7E19197350DA7BA93D9A9AAC2FF05A1A06676D69FCF486083CE7DEE")]
    public void ATaggedDocumentKeepsItsBytes(string? language, string expected) =>
        Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(Tagged(language))));
}
