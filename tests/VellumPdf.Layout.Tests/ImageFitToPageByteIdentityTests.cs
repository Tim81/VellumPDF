// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Core;
using VellumPdf.Document;
using VellumPdf.Fonts;
using VellumPdf.Images;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.PlacementLoopSupport;

namespace VellumPdf.Layout.Tests;

/// <summary>
/// #471: a document that does not set <c>FitToPage</c> is saved as it was before the member
/// existed. Each hash below was taken from the build before the change, with the same code, and
/// is of the file with its streams inflated and its offsets blanked.
/// </summary>
public sealed class ImageFitToPageByteIdentityTests
{
    private static readonly TextStyle Helv = new() { Font = Standard14.Helvetica, FontSize = 10 };

    private static byte[] Bmp(int size)
    {
        var stride = (size * 3 + 3) / 4 * 4;
        var b = new byte[54 + stride * size];
        b[0] = (byte)'B';
        b[1] = (byte)'M';
        BitConverter.GetBytes(b.Length).CopyTo(b, 2);
        BitConverter.GetBytes(54).CopyTo(b, 10);
        BitConverter.GetBytes(40).CopyTo(b, 14);
        BitConverter.GetBytes(size).CopyTo(b, 18);
        BitConverter.GetBytes(size).CopyTo(b, 22);
        BitConverter.GetBytes((short)1).CopyTo(b, 26);
        BitConverter.GetBytes((short)24).CopyTo(b, 28);
        BitConverter.GetBytes(stride * size).CopyTo(b, 34);
        return b;
    }

    private static byte[] Save(double pageW, double pageH, EdgeInsets margins, bool paragraph, double? width, double? height)
    {
        using var doc = new Document
        {
            PageSize = new PdfRectangle(0, 0, pageW, pageH),
            Margins = margins,
            Timestamp = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero),
            DocumentId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F"),
        };
        if (paragraph)
            doc.Add(new Paragraph("Hello", Helv));
        doc.Add(new LayoutImage(BmpImageLoader.Load(Bmp(2))) { Width = width, Height = height });
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    [Theory]
    // #742: re-recorded; the XMP packet begin attribute is now EF BB BF (was C3 AF C2 BB C2 BF).
    [InlineData("width 300", 900, 400, 0, false, 300.0, null, "4959B103B318EB0A2DF177B1BBCAE9D6568E9BC9215FC1B2E6B68F1A0298E6D6")]
    [InlineData("width 400", 900, 400, 0, false, 400.0, null, "0CEF2310C0B887294EA17B3AA7AA8D90F1DB0012ABB23CDF04FC5EBE5931D7EC")]
    [InlineData("height 300", 900, 400, 0, false, null, 300.0, "778A3A9FFA548CD2C763111C808DE89307DE5BEA46304E1D50BF4EDAA1FB64B7")]
    [InlineData("width 401, height 300", 900, 400, 0, false, 401.0, 300.0, "CA7ACC34774485F5E9140AD0EFDB0C6F9BF9C91DA6735F345F69D9863C5139F8")]
    [InlineData("A4, no width", 595.28, 841.89, 72, false, null, null, "526C979E10113D97AE914C87842453A13D9A1C2EFF61342600CB0B64CC6EB381")]
    [InlineData("width 380 after a paragraph", 900, 400, 0, true, 380.0, null, "37FA8B58A6F0FC15EFEDBBF647786BDFA4ABFF72F853EE34E03F372536E5E28E")]
    public void WithoutFitToPage_theFileIsAsItWasBeforeTheMemberExisted(
        string name, double pageW, double pageH, double margin, bool paragraph, double? width, double? height, string sha)
    {
        _ = name;

        var pdf = Save(pageW, pageH, new EdgeInsets(margin), paragraph, width, height);

        Assert.Equal(sha, NormalisedSha256(pdf));
    }
}
