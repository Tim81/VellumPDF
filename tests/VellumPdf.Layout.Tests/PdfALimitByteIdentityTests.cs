// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// A page size at a limit of ISO 19005-2, 6.1.13 keeps its bytes (#666). Recorded on commit 798e517b, before the
// change.
public sealed class PdfALimitByteIdentityTests
{
    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["3x3/None"] = "D0567FAB235E6DB22EA4FB2B8D6D18D603E551D3466CDFE0DFB782D5859CED60",
        ["3x3/PdfA2b"] = "5D660078DCB045B57AD3FE5424B18C41DB1CBA46DF25049CA1946D6342830D79",
        ["3x3/PdfA2u"] = "E62BB96EC91FE40E8BD05DD62C5C798D87941523A37CCB1355C28C8D428A782D",
        ["3x3/PdfA2a"] = "42607D0E1CE22AF79DA66C6944354096B6074B824860118617D28F57807E894A",
        ["3x3/PdfUA1"] = "FC5071229F5A533B1F3A425360CF1A0E08BFC88AB0E8A12B9233F01F9C31C5B5",
        ["14400x14400/None"] = "9AB83E38F9F46A4BD303AAC1DEAFB3961E729022A7E18BE153037EEEA28073FD",
        ["14400x14400/PdfA2b"] = "690059041DDAE4C4B3382BB95944A6CD8A9571DC867F449ADEA6648E999EC280",
        ["14400x14400/PdfA2u"] = "1DE6E810B75828BE8B163E0AA9883A89CA0051ED82EE41E094ABBC9D6752C22A",
        ["14400x14400/PdfA2a"] = "BB85E5E8EC49C77E158DDF1476ED98B6E86057E91B3B20645D4828345212D9A1",
        ["14400x14400/PdfUA1"] = "3FA2B15057C34688520979C85BDDC82793F6E5403DFD6548995EB200BF1474B8",
        ["3x14400/None"] = "64DE43E1A186601A2406240559DF35436A3ABBE5685A2D442582AE1C62CD7719",
        ["3x14400/PdfA2b"] = "6CBDAC8EA7C99E50F4B5CA885BC6EE8F665D54E3810EBB78334F3EB69B3DB134",
        ["3x14400/PdfA2u"] = "1C874FAFA35414165CCEB4F980BCC1FC30975C4F2FAB9FC1E46DC49978DEAA8E",
        ["3x14400/PdfA2a"] = "B4B8DC2A806EFC907D3F66F9BE885FA9449BD04420C003F36E1648DDB62BF57D",
        ["3x14400/PdfUA1"] = "83E71EBC8214DA57D55C24DA3ADCA4F6F6F5D00937C60F4AF70DC7D0ED093BB4",
        ["14400x3/None"] = "D8C44007F9B97622814DB0601948E9914C77E0813770B1EF79A7B794FE7097B8",
        ["14400x3/PdfA2b"] = "595F7845D4612B5F25626A192DA4867A9EBEBD7C86E35C7EB6FE0D0A41FE4CC2",
        ["14400x3/PdfA2u"] = "F0810D9C297E2D47492E1C1BCB05DAC09FEB2595B597B997DF8A156DC781653C",
        ["14400x3/PdfA2a"] = "A8FAB6BB14F54F3A0786A2D6E16A418F212E5D63AAD8C9C31D5DA655C70D7FC4",
        ["14400x3/PdfUA1"] = "5EB5E7FD4AE0B5831F81D5FC53C90411C39728236585BDAF6BE47FFB91510418",
    };

    public static TheoryData<double, double, PdfConformance> Cells()
    {
        var data = new TheoryData<double, double, PdfConformance>();
        foreach (var (w, h) in new[] { (3d, 3d), (14400d, 14400d), (3d, 14400d), (14400d, 3d) })
        {
            foreach (var claim in new[] { PdfConformance.None, PdfConformance.PdfA2b, PdfConformance.PdfA2u, PdfConformance.PdfA2a, PdfConformance.PdfUA1 })
                data.Add(w, h, claim);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void APageSizeAtTheLimitKeepsItsBytes(double width, double height, PdfConformance claim)
    {
        using var doc = NewDocument(claim);
        doc.PageSize = new PdfRectangle(0, 0, width, height);
        doc.Margins = new EdgeInsets(0.5);
        var text = new TextStyle { FontRef = doc.UseTrueTypeFont(DejaVuBytes), FontSize = 0.5 };
        doc.Add(new Paragraph("x", text));
        using var ms = new MemoryStream();
        doc.Save(ms);

        var actual = PlacementLoopSupport.NormalisedSha256(ms.ToArray(), foldToUnicodeLineEnds: true);
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{width}x{height}/{claim}");
        Assert.True(Recorded.TryGetValue(key, out var expected), $"[\"{key}\"] = \"{actual}\",");
        Assert.Equal(expected, actual);
    }
}
