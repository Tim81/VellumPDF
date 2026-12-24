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
    [InlineData(ListStyle.Unordered, PdfConformance.PdfA2a, "D37107534233DE99872A4316F5726C375EF93DEE3153D7C3DC06565DB79DC080")]
    [InlineData(ListStyle.Unordered, PdfConformance.PdfUA1, "A7522B7FB9BD904682915365110EADD5AAF01A28DE612D5D00546B824379FCBB")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.None, "0830B39ED42DF7D80313B79AC5FA43D8008FCBE1C881849C08A66B1CC16C608C")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfA2a, "D2C877069B6B8B1DD90D5ABFFFE1021BA4C7719E9CBBDC92AA03316350277EA7")]
    [InlineData(ListStyle.OrderedDecimal, PdfConformance.PdfUA1, "6D964C5B8648299074BC831F26C90E86A025BAEDB9D0CE6A2E2BA2F94E458A9C")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.None, "D365754A42DB6E897BAF6F460C96F6D2C9153F04B80D8A97D0E0C4F9D822D0E6")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfA2a, "BF27EC7E3B10F0BA0AE5BA9CC806A2CCCADEA38797E1FCE3A6E2563CD7C9EE21")]
    [InlineData(ListStyle.OrderedAlpha, PdfConformance.PdfUA1, "6E933A4A1EC0C7AF6F7CCB218F1F92BF5BB71DC187D20111A1DD7E61969303FF")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.None, "AD68E53CF4A4E8F6970F9A43CF7DD96823DCB09B909DF8CFC4440EA79745B189")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfA2a, "FDDCDCD46238011425F539B6713683BC7BBF49A7CECAA5B626740F2057ECB291")]
    [InlineData(ListStyle.OrderedRoman, PdfConformance.PdfUA1, "5B8CF652D0649B43F87CD01693DC97C6A3195B2084DDF0007AF8E26F99FF0C1B")]
    [InlineData(ListStyle.OrderedUpperAlpha, PdfConformance.None, "935F1F1ECCF7AF66401074014C4B3F9A14F9C9F07EF1FBBDC0D4B27C4DE23064")]
    [InlineData(ListStyle.OrderedUpperAlpha, PdfConformance.PdfA2a, "B3810EA9B0D3976895C1351228AA208C83E0CB80D15AF5D6CD6B0A16DC5B4691")]
    [InlineData(ListStyle.OrderedUpperAlpha, PdfConformance.PdfUA1, "20FD91352216C8BA06A4A952B655F68F799F055E77867147014BA49B63E11369")]
    [InlineData(ListStyle.OrderedUpperRoman, PdfConformance.None, "CB45F84FBDF2613E118F6D59D5E2A8DF9F236A84E532DC7BEF59EAFF694D143F")]
    [InlineData(ListStyle.OrderedUpperRoman, PdfConformance.PdfA2a, "4BB1282B0C769CE7D28780B41244AFD57333B58E3869CE964578FA2A07423251")]
    [InlineData(ListStyle.OrderedUpperRoman, PdfConformance.PdfUA1, "B4DD5C377CF8C53EE3B28E535E42352476495330C246664283364E8BEC8CF2F4")]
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
