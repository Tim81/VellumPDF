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
    // #588: tagged saves re-recorded in this file; a line now ends its last word with a space.
    [InlineData(ListStyle.Unordered, PdfConformance.PdfA2a, "1F4AEEE6D4FBA84BB390052124D4CC8FD5969AE5020F7FCCC58AAA8C41172575")]
    [InlineData(ListStyle.Unordered, PdfConformance.PdfUA1, "1A8EF815A14EA080C26612034FB36DC2A1E974E0DACA65B41A3C56C55ED43676")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.None, "0830B39ED42DF7D80313B79AC5FA43D8008FCBE1C881849C08A66B1CC16C608C")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfA2a, "145A7DB7AF13E09BCA7DC9ADAC3E68A4777E75595DA6E0D7C7E18B9867B56B7F")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfUA1, "32A1749F137E0737DE0A3F5BCFD0A5FD7B87545E6B707322B9A50331658DB9CB")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.None, "D365754A42DB6E897BAF6F460C96F6D2C9153F04B80D8A97D0E0C4F9D822D0E6")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfA2a, "445EC8A74DAE3C074F0359658835A7C3D985FBC6ABD104360CF31BB62EA51C68")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfUA1, "A916264698BA89D3E0EE451C8DE67236811D996339785ADACE3C1BEA7F91C77D")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.None, "AD68E53CF4A4E8F6970F9A43CF7DD96823DCB09B909DF8CFC4440EA79745B189")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfA2a, "161CE5D72AA1717381A8C603251DED2913FD0A695C2A8F5C060FEA98B323718E")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfUA1, "41683E4D2624CAD2F5F6ED06EF68257ED2FEA0C6EC9624042087D88CE9361ABE")]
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
