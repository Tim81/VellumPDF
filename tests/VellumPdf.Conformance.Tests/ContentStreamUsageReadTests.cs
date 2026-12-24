// Copyright © Timothy van der Ham (@Tim81)
// SPDX-License-Identifier: Apache-2.0

using System.Text;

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
    [InlineData("/W 1 ID xEI", "?:a")]
    [InlineData("/F /A85 ID x EI (b) Tj ~>\nEI", "F1:a")]
    [InlineData("/Filter [/AHx] ID 00>EI", "?:a")]
    public void TheContentAfterAnInlineImageIsRead(string image, string show)
        => Assert.Equal([show], Shows($"BT /F1 12 Tf ET BI {image}\nBT (a) Tj ET"));

    [Theory]
    [InlineData("3", 3)]
    [InlineData("3.0", 3)]
    [InlineData("1.5", -1)]
    public void ARealOperandOfTrIsReadAsItsValue(string operand, int mode)
    {
        var usage = ContentStreamUsageStringDecodeTests.Analyze($"BT /F1 12 Tf {operand} Tr (a) Tj ET");

        Assert.Equal(mode, Assert.Single(usage.TextShows).RenderingMode);
    }

    [Fact]
    public void AWrongDigitInAHexStringCostsThatStringOnly()
    {
        const string content = "BT /F1 12 Tf <4G> Tj [<4G> (a)] TJ (b) Tj ET";

        Assert.Equal(["F1:a", "F1:b"], Shows(content));
        Assert.True(ContentStreamUsageStringDecodeTests.Analyze(content).Truncated);
    }

    [Fact]
    public void AStringGivenToTjAndAnArrayInsideAnArrayLoseNothing()
        => Assert.Equal(
            ["F1:a", "F1:b", "F1:c", "F1:d"],
            Shows("BT /F1 12 Tf (a) TJ [(b) [(c)] (d)] TJ ET"));
}
