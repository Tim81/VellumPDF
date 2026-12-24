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
    [InlineData("/W 1 ID xEI BT /F2 12 Tf (\u0001\u0002) Tj ET\nBI /W 1 ID y EI", "?:a")]
    [InlineData("/DP << /K (/F /AHx) >> /F /A85 ID a EI (b) Tj ~>\nEI", "F1:a")]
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

    // An EI without white space before it is taken where content that reads follows it in 128 bytes.
    // What follows here is some spaces and then an item that ends inside those bytes, or past them.
    [Theory]
    [InlineData(125, "", 0, "BT", true)]
    [InlineData(126, "", 0, "BT", false)]
    [InlineData(1, "/", 100, " gs", true)]
    [InlineData(1, "/", 130, " gs", false)]
    [InlineData(1, "(", 100, ") Tj", true)]
    [InlineData(1, "(", 130, ") Tj", false)]
    [InlineData(1, "%", 100, "\n", true)]
    [InlineData(1, "%", 130, "\n", false)]
    [InlineData(100, "/Tag << >> BDC", 0, "", true)]
    [InlineData(122, "/Tag << >> BDC", 0, "", false)]
    public void TheContentAfterEiIsLookedAtFor128Bytes(int spaces, string open, int length, string close, bool taken)
    {
        var content = "BT /F1 12 Tf ET BI /W 1 ID xEI" + new string(' ', spaces) + open
            + new string('x', length) + close + " BT (z) Tj ET";

        Assert.Equal(taken, Shows(content).Contains("F1:z"));
    }

    // /F is sound. No Tf selects /G or /H: /G has a program and a /ToUnicode that do not decode, and
    // /H an /Encoding stream that does not decode.
    [Theory]
    [InlineData(PdfConformance.PdfA2B)]
    [InlineData(PdfConformance.PdfUA1)]
    public void AnUnselectedDamagedFontAndAnEmptyFontNameFailNoGlyphOrCMapRule(PdfConformance level)
    {
        var file = new HandFile();
        var sound = file.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var broken = file.AddStream("/Filter /NoSuchFilter", [1, 2, 3, 4]);
        var damaged = AppearanceFontDictionaryTests.CidFont(
            file, "DejaVuSans", broken, "/CIDToGIDMap /Identity");
        var unselected = file.Add(
            "<< /Type /Font /Subtype /Type0 /BaseFont /DejaVuSans /Encoding /Identity-H "
            + $"/DescendantFonts [{damaged} 0 R] /ToUnicode {broken} 0 R >>");
        var unencoded = AppearanceFontDictionaryTests.Type0(file, $"{broken} 0 R", damaged);
        file.PageShowingWith(
            $"<< /Font << /F {sound} 0 R /G {unselected} 0 R /H {unencoded} 0 R >> >>", "BT /F 12 Tf (a) Tj / 12 Tf (b) Tj ET");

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

    // Where an EI is passed over, no font from before the image is used after it.
    [Theory]
    [InlineData(
        "BT /F1 12 Tf ET q BI /W 1 ID xEI Q BT /F2 12 Tf (\u0001\u0002) Tj ET\n"
        + "q BI /W 1 ID y EI Q BT (b) Tj ET", "?:b")]
    [InlineData("BT /F1 12 Tf ET BI /W 1 ID y EI/F2 12 Tf (\u0001\u0002) Tj\nBI /W 1 ID y EI BT (b) Tj ET", "?:b")]
    [InlineData(
        "q BI /W 1 ID y EI/F1 (\u0001) Tj\nBI /W 1 ID y EI Q BT /F2 12 Tf ET q BT /F1 12 Tf ET Q BT (b) Tj ET",
        "F2:b")]
    [InlineData("BT /F1 12 Tf ET q BI /W 1 ID x EI Q BT (b) Tj ET", "F1:b")]
    public void AFontSavedBeforeAnImageWithAnEiPassedOverIsNotUsedAfterIt(string content, string last)
        => Assert.Equal(last, Shows(content)[^1]);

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

    [Theory]
    [InlineData("/Font [5 0 R 12]", null)]
    [InlineData("/CA 1", "F1")]
    public void TheFontIsUnknownAfterAGsThatSetsAFont(string state, string? after)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze(
            "BT /F1 12 Tf (a) Tj /G gs (b) Tj ET", $"/ExtGState << /G << {state} >> >>");

        Assert.Equal(["F1", after], usage.TextShows.Select(show => show.FontResourceName));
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
