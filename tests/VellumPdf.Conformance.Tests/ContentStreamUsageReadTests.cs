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
    public void TheContentAfterAnInlineImageIsRead(string image, string show)
        => Assert.Equal([show], Shows($"BT /F1 12 Tf ET BI {image}\nBT (a) Tj ET"));

    [Fact]
    public void AFontSavedByQComesBackAfterAnInlineImage()
        => Assert.Equal(
            ["F1:a"], Shows("BT /F1 12 Tf ET q BI /W 1 ID xEI BI /W 1 ID y EI Q BT (a) Tj ET"));

    // The first image has five samples: A, E, I, 0Ah and 90h.
    [Theory]
    [InlineData("q BI /W 5 /H 1 /CS /G /BPC 8 ID AEI\n\u0090EI Q", 0)]
    [InlineData("q BI /W 1 /H 1 /CS /G /BPC 8 ID xEI Q zz", 1)]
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
