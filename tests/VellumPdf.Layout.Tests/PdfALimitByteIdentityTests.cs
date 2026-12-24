// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using VellumPdf.Document;
using VellumPdf.Layout.Core;
using VellumPdf.Layout.Elements;
using static VellumPdf.Layout.Tests.FontReportSupport;
using LayoutDocument = VellumPdf.Layout.Document;

namespace VellumPdf.Layout.Tests;

// A page size at a limit of ISO 19005-2, 6.1.13 keeps its bytes (#666). Recorded on commit 798e517b, before the
// change. The tagged rows (PDF/A-2a, PDF/UA-1) were re-recorded on main d092502b, where a tagged line ends in
// a space (#588).
public sealed class PdfALimitByteIdentityTests
{
    private static readonly Dictionary<string, string> Recorded = new(StringComparer.Ordinal)
    {
        ["3x3/None"] = "D0567FAB235E6DB22EA4FB2B8D6D18D603E551D3466CDFE0DFB782D5859CED60",
        ["3x3/PdfA2b"] = "5D660078DCB045B57AD3FE5424B18C41DB1CBA46DF25049CA1946D6342830D79",
        ["3x3/PdfA2u"] = "E62BB96EC91FE40E8BD05DD62C5C798D87941523A37CCB1355C28C8D428A782D",
        ["3x3/PdfA2a"] = "F767E5E0B92B4994423C7BF5E5B46E6E310C7016B74943C843C8987060DF6C6D",
        ["3x3/PdfUA1"] = "0E3506512B05C8EB796DA5E1FFD1E475DC48FEF64982718F2EB5B7C22BEFED27",
        ["14400x14400/None"] = "9AB83E38F9F46A4BD303AAC1DEAFB3961E729022A7E18BE153037EEEA28073FD",
        ["14400x14400/PdfA2b"] = "690059041DDAE4C4B3382BB95944A6CD8A9571DC867F449ADEA6648E999EC280",
        ["14400x14400/PdfA2u"] = "1DE6E810B75828BE8B163E0AA9883A89CA0051ED82EE41E094ABBC9D6752C22A",
        ["14400x14400/PdfA2a"] = "6065A2E9BFBB23EF216C02DD6BE486A2B4F1A486CAF5669EF84A08B4B75865FB",
        ["14400x14400/PdfUA1"] = "50E7D749A5D5D4BE3402F9CAEF05FD66C92078E652B3B2FC53A15A155174C9F4",
        ["3x14400/None"] = "64DE43E1A186601A2406240559DF35436A3ABBE5685A2D442582AE1C62CD7719",
        ["3x14400/PdfA2b"] = "6CBDAC8EA7C99E50F4B5CA885BC6EE8F665D54E3810EBB78334F3EB69B3DB134",
        ["3x14400/PdfA2u"] = "1C874FAFA35414165CCEB4F980BCC1FC30975C4F2FAB9FC1E46DC49978DEAA8E",
        ["3x14400/PdfA2a"] = "9316CE19473A5D15D081C2E46010F8B918ED157C789D9FBBDEB5C97E88E3BB39",
        ["3x14400/PdfUA1"] = "6A6E7C8DA536CFBF9DC1FE7EF128FB01E5FA5323FA27CE2237B7D6807CB86787",
        ["14400x3/None"] = "D8C44007F9B97622814DB0601948E9914C77E0813770B1EF79A7B794FE7097B8",
        ["14400x3/PdfA2b"] = "595F7845D4612B5F25626A192DA4867A9EBEBD7C86E35C7EB6FE0D0A41FE4CC2",
        ["14400x3/PdfA2u"] = "F0810D9C297E2D47492E1C1BCB05DAC09FEB2595B597B997DF8A156DC781653C",
        ["14400x3/PdfA2a"] = "82D63E487E94EACCB39DA243AD8DA50773E64850694E713CF18696783803304F",
        ["14400x3/PdfUA1"] = "40D8C19ECB9707AFD6A001C00A778E59D8D302F8283F49592C71EDC87B91C365",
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
