// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// The bytes of the unordered and the ordered list styles, recorded before a later change to the list
// styles (#302): a nested list that a page end splits, with no claim, under PDF/A-2a and under PDF/UA-1.
public sealed class ListStylePinTests
{
    [Theory]
    [InlineData(ListStyle.Unordered, PdfConformance.None, "A2FE8F7448FE567DBFD2C558C8067DEBC37A7C8A5D7F775C74234CD1C7F5F8DF")]
    [InlineData(ListStyle.Unordered, PdfConformance.PdfA2a, "364826229E8C7EB4557F77442259227177AF4A00325C11E1352F27934BB8212E")]
    [InlineData(ListStyle.Unordered, PdfConformance.PdfUA1, "E3700033904A0EE54E4638609FBEDA44262EE7F4BD5FBBAE8EA4600916BFB9D0")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.None, "0830B39ED42DF7D80313B79AC5FA43D8008FCBE1C881849C08A66B1CC16C608C")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfA2a, "BE13E459089B03265048A5B105BBFEE011E20F39904D3CECC973312CB3AD823F")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfUA1, "DC904C35E98629A6D884E7A38AE7B22DDCBF594D24A3C660931D58DF92A3B85D")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.None, "D365754A42DB6E897BAF6F460C96F6D2C9153F04B80D8A97D0E0C4F9D822D0E6")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfA2a, "87C73BA69344112110124350D72A4AE84CF4B3E9C4FA490CD62125E76034C21A")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfUA1, "4B6621B40C03F1C99178C1F86BC577E69E4780AD7438E3380A31B1444996D405")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.None, "AD68E53CF4A4E8F6970F9A43CF7DD96823DCB09B909DF8CFC4440EA79745B189")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfA2a, "FB4040FF2C63BF7387840B4A778A6F49EFFE28D76F0FD8DC52A4D3D70624EFF7")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfUA1, "2A6E12978E96F63EBE77D15DCDFCA7FDD9BF2F951E58AD3630CDBBE3CB2453AF")]
    [InlineData(ListStyle.OrderedUpperAlpha, PdfConformance.None, "935F1F1ECCF7AF66401074014C4B3F9A14F9C9F07EF1FBBDC0D4B27C4DE23064")]
    [InlineData(ListStyle.OrderedUpperAlpha, PdfConformance.PdfA2a, "38C48B279E5412A9CAE9F6DB50B75950F3D65022FA7B243E2C0C021503587FF4")]
    [InlineData(ListStyle.OrderedUpperAlpha, PdfConformance.PdfUA1, "87904D9025359DC45BE52BA3F17F13BB7484EAB5B11D3164C1CABFF1B5074D56")]
    [InlineData(ListStyle.OrderedUpperRoman, PdfConformance.None, "CB45F84FBDF2613E118F6D59D5E2A8DF9F236A84E532DC7BEF59EAFF694D143F")]
    [InlineData(ListStyle.OrderedUpperRoman, PdfConformance.PdfA2a, "59D6638A3171D9E328292E6C7A3882155740981179A81B4C8AC9D1D98AB05883")]
    [InlineData(ListStyle.OrderedUpperRoman, PdfConformance.PdfUA1, "0A276D19A9403F721A557A853C567E98194FCF53C6C4282C718BC916023AEB40")]
    public void TheUnorderedAndOrderedStylesKeepTheirBytes(ListStyle style, PdfConformance claim, string expected) =>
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
