// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using HandFile = VellumPdf.Conformance.Tests.AppearanceFontInputTests.HandFile;

namespace VellumPdf.Conformance.Tests;

/// <summary>What <c>ContentStreamUsage</c> reads from a page's content stream.</summary>
public sealed class ContentStreamUsageReadTests
{
    // One entry per show: the font and the string.
    private static string[] Shows(string content) =>
    [
        .. ContentStreamUsageStringDecodeTests.Analyze(content).TextShows
            .Select(show => $"{show.FontResourceName ?? "?"}:{Encoding.Latin1.GetString(show.Bytes)}"),
    ];

    [Theory]
    [InlineData("/W 1 ID x EI", "F1:a")]
    [InlineData("/W 1 ID xEI", "F1:a")]
    [InlineData("/W 1 ID xEI\nBI /W 1 ID y EI", "?:a")]
    [InlineData("/F /A85 ID a EI (b) Tj ~>\nEI", "F1:a")]
    [InlineData("/Filter [/AHx] ID 00>EI", "F1:a")]
    [InlineData("/W 1 ID x EI/F1 12 Tf", "F1:a")]
    public void TheContentAfterAnInlineImageIsRead(string image, string show)
        => Assert.Equal([show], Shows($"BT /F1 12 Tf ET BI {image}\nBT (a) Tj ET"));

    // EI stands between white space, and what follows it is longer than 128 bytes.
    [Theory]
    [InlineData("/Span << /ActualText (", ") >> BDC ", " EMC")]
    [InlineData("%", "\n", "")]
    [InlineData("(", ") pop ", "")]
    public void ALongOperandAfterAnInlineImageIsReadWithTheImageEnded(string open, string close, string end)
    {
        var content = "BT /F1 12 Tf ET BI /W 1 ID x EI\n" + open + new string('x', 130) + close
            + "/F2 12 Tf BT (a) Tj ET" + end + "\nBI /W 1 ID y EI\nBT (b) Tj ET";

        Assert.Equal(["F2:a", "F2:b"], Shows(content));
    }

    // /F is sound, /G has a program that does not decode and no Tf selects it.
    [Theory]
    [InlineData(PdfConformance.PdfA2B)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AnUnselectedDamagedFontAndAnEmptyFontNameFailNoRule(PdfConformance level)
    {
        var file = new HandFile();
        var sound = file.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var damaged = AppearanceFontDictionaryTests.CidFont(
            file, "DejaVuSans", file.AddStream("/Filter /NoSuchFilter", [1, 2, 3, 4]), "/CIDToGIDMap /Identity");
        var unselected = AppearanceFontDictionaryTests.Type0(file, "/Identity-H", damaged);
        file.PageShowingWith(
            $"<< /Font << /F {sound} 0 R /G {unselected} 0 R >> >>", "BT /F 12 Tf (a) Tj / 12 Tf (b) Tj ET");

        string[] rules =
        [
            "ISO19005-2:6.2.11.4.1-glyph-present", "ISO19005-2:6.1.13-10", "ISO19005-2:6.2.11.3.3-2",
            "ISO14289-1:7.21.4.1-2", "ISO14289-1:7.21.5-1", "ISO14289-1:7.21.8-1", "ISO14289-1:7.21.7-2",
        ];
        Assert.DoesNotContain(
            AppearanceFontDictionaryTests.Found(file.ToBytes(), level),
            a => rules.Contains(a.RuleId) && a.Message.StartsWith("Rule evaluation failed", StringComparison.Ordinal));
    }

    [Fact]
    public void AFontSavedByQComesBackAfterAnInlineImage()
        => Assert.Equal(
            ["F1:a"], Shows("BT /F1 12 Tf ET q BI /W 1 ID xEI BI /W 1 ID y EI Q BT (a) Tj ET"));

    // Five samples A, E, I, 0Ah, 90h; samples that read as words; an unknown word after EI.
    [Theory]
    [InlineData("q BI /W 5 /H 1 /CS /G /BPC 8 ID AEI\n\u0090EI Q", 0)]
    [InlineData("q BI /W 9 /H 1 /CS /G /BPC 8 ID AEI hello EI Q", 0)]
    [InlineData("q BI /W 1 /H 1 /CS /G /BPC 8 ID xEI Q zz", 1)]
    [InlineData("q BI /W 1 /H 1 /CS /G /BPC 8 ID x EI zz", 1)]
    public void TheOperatorRuleReadsOnAfterAnInlineImage(string content, int findings)
    {
        var file = new HandFile();
        var font = file.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        file.PageWithContents(font, [file.AddStream("", Encoding.Latin1.GetBytes(content))]);

        Assert.Equal(
            findings,
            AppearanceFontDictionaryTests.Found(file.ToBytes(), PdfConformance.PdfA2B)
                .Count(a => a.RuleId == "ISO19005-2:6.2.2-1"));
    }

    [Theory]
    [InlineData("3", 3)]
    [InlineData("3.0", 3)]
    [InlineData("1.5", -1)]
    [InlineData("3 Tr /foo", 3)]
    public void TheOperandOfTrIsReadAsItsValue(string operand, int mode)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze($"BT /F1 12 Tf {operand} Tr (a) Tj ET");

        Assert.Equal(mode, Assert.Single(usage.TextShows).RenderingMode);
    }

    [Fact]
    public void AFontSetByGsIsUnknown()
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze(
            "BT /F1 12 Tf (a) Tj /G gs (b) Tj ET", "/ExtGState << /G << /Font [5 0 R 12] >> >>");

        Assert.Equal(["F1", null], usage.TextShows.Select(show => show.FontResourceName));
    }

    [Fact]
    public void AHexStringWithAWrongDigitIsReadFromItsValidDigits()
    {
        const string content = "BT /F1 12 Tf <4G1> Tj [<4G1> (a)] TJ (b) Tj ET";

        Assert.Equal(["F1:A", "F1:A", "F1:a", "F1:b"], Shows(content));
        Assert.True(ContentStreamUsageStringDecodeTests.Analyze(content).Truncated);
    }

    [Fact]
    public void AStringGivenToTjAndAnArrayInsideAnArrayLoseNothing()
        => Assert.Equal(
            ["F1:a", "F1:b", "F1:c", "F1:d"],
            Shows("BT /F1 12 Tf (a) TJ [(b) [(c)] (d)] TJ ET"));
}
