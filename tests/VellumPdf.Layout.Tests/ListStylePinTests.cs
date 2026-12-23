// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// The bytes of the four list styles that shipped before the uppercase ones (#302): a nested list that
// a page end splits, with no claim, under PDF/A-2a and under PDF/UA-1.
public sealed class ListStylePinTests
{
    [Theory]
    [InlineData(ListStyle.Unordered, PdfConformance.None, "A2FE8F7448FE567DBFD2C558C8067DEBC37A7C8A5D7F775C74234CD1C7F5F8DF")]
    [InlineData(ListStyle.Unordered, PdfConformance.PdfA2a, "364826229E8C7EB4557F77442259227177AF4A00325C11E1352F27934BB8212E")]
    // #844: re-recorded; a /Lang in printable ASCII is a plain literal.
    [InlineData(ListStyle.Unordered, PdfConformance.PdfUA1, "CF227A1CE99DCAAAFE54284599A2DA54424D7C82F9941DF517205B5D49EC922A")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.None, "0830B39ED42DF7D80313B79AC5FA43D8008FCBE1C881849C08A66B1CC16C608C")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfA2a, "BE13E459089B03265048A5B105BBFEE011E20F39904D3CECC973312CB3AD823F")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfUA1, "F30AB119966B0E76A1A31639BB4FC306B92F03219C1CA22609355BFAFF9591B1")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.None, "D365754A42DB6E897BAF6F460C96F6D2C9153F04B80D8A97D0E0C4F9D822D0E6")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfA2a, "87C73BA69344112110124350D72A4AE84CF4B3E9C4FA490CD62125E76034C21A")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfUA1, "5D657C452896BA7BE92998C794B699D25AB33B5E02945131D0DC299FEE12AACF")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.None, "AD68E53CF4A4E8F6970F9A43CF7DD96823DCB09B909DF8CFC4440EA79745B189")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfA2a, "FB4040FF2C63BF7387840B4A778A6F49EFFE28D76F0FD8DC52A4D3D70624EFF7")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfUA1, "01068EB10534CA58A63A7DB3C4953C0ABF31292AB6375D8A73C17F7D9C125D74")]
    public void TheStylesThatShippedBeforeKeepTheirBytes(ListStyle style, PdfConformance claim, string expected) =>
        Assert.Equal(expected, PlacementLoopSupport.NormalisedSha256(Saved(style, claim), foldToUnicodeLineEnds: true));

    private static byte[] Saved(ListStyle style, PdfConformance claim)
    {
        using var doc = NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, 300, 200);
        var text = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 9 };
        var list = new ListElement(style) { DefaultStyle = text };
        for (var i = 1; i <= 30; i++)
        {
            var item = new ListItem($"item {i}", text);
            if (i == 2) item.AddChild("child").AddChild("second child");
            list.Add(item);
        }

        doc.Add(list);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }
}
